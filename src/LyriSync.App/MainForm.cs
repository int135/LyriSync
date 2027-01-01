using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading.Channels;
using LyriSync.App.Services;
using LyriSync.Core;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace LyriSync.App;

internal sealed class MainForm : Form
{
    private const int WmHotkey = 0x0312;
    private const int HotkeyPrevId = 0x4C50;
    private const int HotkeyNextId = 0x4C51;
    private const string AppVersion = "1.0.4";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private readonly WebView2 _webView = new();
    private readonly AppSettings _settings;
    private readonly SettingsStore _store = new();
    private readonly SmtcService _smtc = new();
    private readonly QrcMemoryReader _reader = new();
    private readonly QrcCacheReader _cacheReader = new();
    private readonly PhoneticAnnotator _phonetics = new();
    private readonly PlaybackEngine _engine;
    private readonly CancellationTokenSource _cts = new();
    private readonly Channel<HostEvent> _events = Channel.CreateUnbounded<HostEvent>(
        new UnboundedChannelOptions { SingleReader = true, SingleWriter = false });
    private readonly SemaphoreSlim _wake = new(0, 1);
    private readonly RecentLyricsCache _lyricsCache = new(8);
    private readonly object _settingsLock = new();

    private volatile bool _webReady;
    private volatile string? _hotkeyError;
    private bool _started;
    private bool _closing;
    private bool _listingLocalFonts;
    private bool _fontListRequested;
    private bool _refreshLocalFonts;
    private Task? _monitorTask;

    // All fields below are owned by the single monitor loop, except where noted.
    private PlaybackSnapshot _snapshot = Disconnected();
    private string _trackKey = "";
    private int _trackGeneration;
    private long _trackDurationMs;
    private bool _lyricsHasSecondary;
    private object? _lastStateMetadata;
    private long _lastStateMetadataTick;
    private string _lyricsStatus = "idle";
    private string? _lyricsNote;
    private int _scanAttempts;
    private DateTime _nextScanAt = DateTime.MinValue;
    private int _scanId;
    private bool _scanInFlight;
    private CancellationTokenSource? _scanCts;
    private LyricsDocument? _lyrics;
    private DateTime _lastNoticeUtc = DateTime.MinValue;
    private string _lastNotice = "";


    // Window chrome is owned entirely by the WinForms UI thread.
    private const int WmNcCalcSize = 0x0083;
    private const int WmNcHitTest = 0x0084;
    private const int WmGetMinMaxInfo = 0x0024;
    private const uint WmNcLeftButtonDown = 0x00A1;
    private const int HtCaption = 2;
    private const int HtLeft = 10, HtRight = 11, HtTop = 12, HtTopLeft = 13, HtTopRight = 14;
    private const int HtBottom = 15, HtBottomLeft = 16, HtBottomRight = 17;
    private const int WsCaption = 0x00C00000;
    private const int WsThickFrame = 0x00040000;
    private const int WsSystemMenu = 0x00080000;
    private const int WsMinimizeBox = 0x00020000;
    private const int WsMaximizeBox = 0x00010000;

    private bool _chromeReady;
    private bool _fullScreen;
    private bool _changingWindowMode;
    private bool? _reportedMaximized;
    private bool? _reportedFullscreen;
    private Size _lastNormalClientSize;
    private Rectangle _beforeFullScreenBounds;
    private FormWindowState _beforeFullScreenState;

    [StructLayout(LayoutKind.Sequential)]
    private struct ChromePoint
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ChromeMinMaxInfo
    {
        public ChromePoint Reserved;
        public ChromePoint MaxSize;
        public ChromePoint MaxPosition;
        public ChromePoint MinTrackSize;
        public ChromePoint MaxTrackSize;
    }

    [DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern IntPtr ChromeSendMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            // Retain native resize/Snap, taskbar and window controls without a
            // system-painted caption. The client supplies its own chrome.
            cp.Style &= ~WsCaption;
            cp.Style |= WsThickFrame | WsSystemMenu | WsMinimizeBox | WsMaximizeBox;
            return cp;
        }
    }

    public MainForm()
    {
        _settings = _store.Load();
        _engine = new PlaybackEngine(_settings.AutoPauseEnabled, _settings.PauseSeconds);
        BuildForm();
    }


    private int ChromeGrip => Math.Max(5, (int)Math.Round(6 * DeviceDpi / 96.0));

    private void RefreshWindowChrome()
    {
        if (!_chromeReady || _closing || IsDisposed) return;
        var normal = !_fullScreen && WindowState == FormWindowState.Normal;
        var padding = normal ? new Padding(ChromeGrip) : System.Windows.Forms.Padding.Empty;
        if (Padding != padding) Padding = padding;

        if (normal && !_changingWindowMode && ClientSize.Width > 0 && ClientSize.Height > 0)
            _lastNormalClientSize = ClientSize;

        ReportWindowChrome();
    }

    private void ReportWindowChrome(bool force = false)
    {
        if (!_webReady) return;
        var maximized = !_fullScreen && WindowState == FormWindowState.Maximized;
        if (!force && _reportedMaximized == maximized && _reportedFullscreen == _fullScreen) return;
        _reportedMaximized = maximized;
        _reportedFullscreen = _fullScreen;
        PostToWeb(new { type = "windowChrome", maximized, fullscreen = _fullScreen });
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        RefreshWindowChrome();
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        RefreshWindowChrome();
    }

    private void MaximizeWindow()
    {
        MaximizedBounds = Screen.FromHandle(Handle).WorkingArea;
        WindowState = FormWindowState.Maximized;
        RefreshWindowChrome();
    }

    private void ToggleWindowMaximized()
    {
        if (_fullScreen)
        {
            ExitFullScreen();
            return;
        }

        if (WindowState == FormWindowState.Maximized) WindowState = FormWindowState.Normal;
        else MaximizeWindow();
        RefreshWindowChrome();
    }

    private Rectangle FitWindowBounds(Rectangle candidate)
    {
        var work = Screen.FromRectangle(candidate).WorkingArea;
        var width = Math.Clamp(candidate.Width, MinimumSize.Width, Math.Max(MinimumSize.Width, work.Width));
        var height = Math.Clamp(candidate.Height, MinimumSize.Height, Math.Max(MinimumSize.Height, work.Height));
        var left = Math.Clamp(candidate.Left, work.Left, Math.Max(work.Left, work.Right - width));
        var top = Math.Clamp(candidate.Top, work.Top, Math.Max(work.Top, work.Bottom - height));
        return new Rectangle(left, top, width, height);
    }

    private Rectangle NormalRestoreBounds()
    {
        if (WindowState == FormWindowState.Normal) return Bounds;
        var restore = RestoreBounds;
        return restore.Width > 0 && restore.Height > 0
            ? restore
            : new Rectangle(Location, new Size(Math.Max(MinimumSize.Width, _settings.WindowWidth),
                                                 Math.Max(MinimumSize.Height, _settings.WindowHeight)));
    }

    private void ToggleFullScreen()
    {
        if (_fullScreen)
        {
            ExitFullScreen();
            return;
        }
        if (WindowState == FormWindowState.Minimized) return;

        var screen = Screen.FromHandle(Handle);
        _beforeFullScreenState = WindowState;
        _beforeFullScreenBounds = NormalRestoreBounds();
        _changingWindowMode = true;
        _fullScreen = true;
        try
        {
            WindowState = FormWindowState.Normal;
            Padding = System.Windows.Forms.Padding.Empty;
            Bounds = screen.Bounds;
        }
        finally
        {
            _changingWindowMode = false;
            RefreshWindowChrome();
        }
    }

    private void ExitFullScreen()
    {
        if (!_fullScreen) return;
        _changingWindowMode = true;
        _fullScreen = false;
        try
        {
            WindowState = FormWindowState.Normal;
            Bounds = FitWindowBounds(_beforeFullScreenBounds);
            if (_beforeFullScreenState == FormWindowState.Maximized)
                MaximizeWindow();
        }
        finally
        {
            _changingWindowMode = false;
            RefreshWindowChrome();
        }
    }

    private void BeginWindowDrag()
    {
        if (_fullScreen || WindowState == FormWindowState.Minimized ||
            (Control.MouseButtons & MouseButtons.Left) == 0) return;

        if (WindowState == FormWindowState.Maximized)
        {
            var cursor = Cursor.Position;
            var previous = Bounds;
            var restore = NormalRestoreBounds();
            var ratio = Math.Clamp((double)(cursor.X - previous.Left) / Math.Max(1, previous.Width), 0.0, 1.0);
            var yOffset = Math.Clamp(cursor.Y - previous.Top, 0, Math.Max(10, (int)Math.Round(30 * DeviceDpi / 96.0)));
            _changingWindowMode = true;
            try
            {
                WindowState = FormWindowState.Normal;
                Bounds = FitWindowBounds(new Rectangle(cursor.X - (int)Math.Round(restore.Width * ratio),
                    cursor.Y - yOffset, restore.Width, restore.Height));
            }
            finally
            {
                _changingWindowMode = false;
                RefreshWindowChrome();
            }
        }

        ReleaseCapture();
        ChromeSendMessage(Handle, WmNcLeftButtonDown, (IntPtr)HtCaption, IntPtr.Zero);
    }

    private void ApplyMaximizedWorkingArea(ref Message m)
    {
        var screen = Screen.FromHandle(m.HWnd);
        var bounds = screen.Bounds;
        var work = _fullScreen ? bounds : screen.WorkingArea;
        var info = Marshal.PtrToStructure<ChromeMinMaxInfo>(m.LParam);
        info.MaxPosition.X = work.Left - bounds.Left;
        info.MaxPosition.Y = work.Top - bounds.Top;
        info.MaxSize.X = work.Width;
        info.MaxSize.Y = work.Height;
        // Respect the application's minimum unless the display itself is
        // smaller. Maximizing must never clip the taskbar unnecessarily.
        info.MinTrackSize.X = Math.Min(MinimumSize.Width, work.Width);
        info.MinTrackSize.Y = Math.Min(MinimumSize.Height, work.Height);
        Marshal.StructureToPtr(info, m.LParam, false);
    }

    private int WindowResizeHit(IntPtr coordinates)
    {
        if (_fullScreen || WindowState != FormWindowState.Normal) return 0;
        var packed = coordinates.ToInt64();
        var screenPoint = new Point(unchecked((short)(packed & 0xffff)), unchecked((short)((packed >> 16) & 0xffff)));
        var p = PointToClient(screenPoint);
        var grip = ChromeGrip;
        if (p.X < 0 || p.Y < 0 || p.X >= ClientSize.Width || p.Y >= ClientSize.Height) return 0;
        var left = p.X < grip;
        var right = p.X >= ClientSize.Width - grip;
        var top = p.Y < grip;
        var bottom = p.Y >= ClientSize.Height - grip;
        if (top && left) return HtTopLeft;
        if (top && right) return HtTopRight;
        if (bottom && left) return HtBottomLeft;
        if (bottom && right) return HtBottomRight;
        if (top) return HtTop;
        if (bottom) return HtBottom;
        if (left) return HtLeft;
        if (right) return HtRight;
        return 0;
    }

    private void BuildForm()
    {
        SuspendLayout();
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = "LyriSync · QQ 音乐跟唱助手";
        FormBorderStyle = FormBorderStyle.None;
        BackColor = Color.Black;
        ForeColor = Color.White;
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(1100, 740);
        ClientSize = new Size(_settings.WindowWidth, _settings.WindowHeight);
        TopMost = _settings.Topmost;
        try
        {
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        }
        catch
        {
            // The embedded application icon is optional.
        }

        _webView.Dock = DockStyle.Fill;
        _webView.DefaultBackgroundColor = Color.Black;
        _webView.AllowExternalDrop = false;
        _webView.ZoomFactor = 1.0;
        Controls.Add(_webView);
        ResumeLayout(false);
        PerformLayout();
        _chromeReady = true;
        RefreshWindowChrome();
    }

    protected override async void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (_started) return;
        _started = true;
        MaximizeWindow();

        RegisterInitialHotkeys();
        _monitorTask = Task.Run(() => MonitorLoopAsync(_cts.Token));

        try
        {
            await InitializeWebViewAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                "无法初始化内嵌界面（WebView2）：\n" + ex.Message +
                "\n\n请确认系统已安装 Microsoft Edge WebView2 Runtime。",
                "LyriSync", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async Task InitializeWebViewAsync()
    {
        var dataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LyriSync", "WebView2");
        Directory.CreateDirectory(dataDir);
        CoreWebView2Environment environment;
#if DEBUG
        if (!string.IsNullOrEmpty(Program.DebugBrowserArguments))
        {
            var options = new CoreWebView2EnvironmentOptions(Program.DebugBrowserArguments);
            environment = await CoreWebView2Environment.CreateAsync(null, dataDir, options);
        }
        else
#endif
        {
            environment = await CoreWebView2Environment.CreateAsync(null, dataDir);
        }
        await _webView.EnsureCoreWebView2Async(environment);

        var core = _webView.CoreWebView2;
        core.Settings.AreDefaultContextMenusEnabled = false;
        core.Settings.IsStatusBarEnabled = false;
        core.Settings.IsZoomControlEnabled = false;
        core.Settings.AreBrowserAcceleratorKeysEnabled = true;
#if DEBUG
        core.Settings.AreDevToolsEnabled = true;
#else
        core.Settings.AreDevToolsEnabled = false;
#endif
        core.WebMessageReceived += OnWebMessageReceived;

        var assetsDir = Path.Combine(AppContext.BaseDirectory, "assets");
        if (!Directory.Exists(assetsDir))
            throw new DirectoryNotFoundException("界面资源目录不存在：" + assetsDir);

        core.SetVirtualHostNameToFolderMapping(
            "appassets.local", assetsDir, CoreWebView2HostResourceAccessKind.Allow);
        core.Navigate("https://appassets.local/index.html");
    }

    protected override void WndProc(ref Message m)
    {
        const int WmFontChange = 0x001D;
        if (m.Msg == WmFontChange && _fontListRequested && _webReady && !_closing)
        {
            // A font may be installed/removed while the appearance page is still open.
            if (_listingLocalFonts) _refreshLocalFonts = true;
            else _ = ReportLocalFontsAsync();
        }
        if (m.Msg == WmNcCalcSize)
        {
            // Entire outer frame belongs to the black client surface.
            m.Result = IntPtr.Zero;
            return;
        }
        if (m.Msg == WmGetMinMaxInfo && m.LParam != IntPtr.Zero)
        {
            base.WndProc(ref m);
            ApplyMaximizedWorkingArea(ref m);
            return;
        }
        if (m.Msg == WmNcHitTest)
        {
            base.WndProc(ref m);
            var hit = WindowResizeHit(m.LParam);
            if (hit != 0) m.Result = (IntPtr)hit;
            return;
        }
        if (m.Msg == WmHotkey)
        {
            var id = m.WParam.ToInt32();
            if (id == HotkeyPrevId || id == HotkeyNextId)
            {
                Enqueue(new HotkeyEvent(id == HotkeyPrevId ? "prev" : "next"));
                return;
            }
        }
        base.WndProc(ref m);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        _closing = true;
        _webReady = false;
        UnregisterHotkeys();
        try { _cts.Cancel(); } catch { /* ignore */ }

        if (_lastNormalClientSize.Width > 0 && _lastNormalClientSize.Height > 0)
        {
            var clientWidth = _lastNormalClientSize.Width;
            var clientHeight = _lastNormalClientSize.Height;
            UpdateSettings(s =>
            {
                s.WindowWidth = Math.Clamp(clientWidth, 1060, 4000);
                s.WindowHeight = Math.Clamp(clientHeight, 680, 3000);
            });
        }

        try { _webView.Dispose(); } catch { /* ignore */ }
        base.OnFormClosing(e);
    }

    // ------------------------------------------------------------------------------------
    // WebView2 <-> host bridge
    // ------------------------------------------------------------------------------------

    private void OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        try
        {
            using var document = JsonDocument.Parse(e.WebMessageAsJson);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("type", out var typeElement) ||
                typeElement.ValueKind != JsonValueKind.String)
                return;

            var type = typeElement.GetString() ?? "";
            switch (type)
            {
                case "ready":
                    _webReady = true;
                    ReportWindowChrome(force: true);
                    Enqueue(new UiCommandEvent("sync", root.Clone()));
                    break;
                case "requestLocalFonts":
                    if (IsLocalFontRequestPage(e.Source))
                    {
                        _fontListRequested = true;
                        _ = ReportLocalFontsAsync();
                    }
                    break;
                case "windowMinimize":
                    WindowState = FormWindowState.Minimized;
                    break;
                case "windowMaximize":
                    ToggleWindowMaximized();
                    break;
                case "windowFullScreen":
                    ToggleFullScreen();
                    break;
                case "windowExitFullScreen":
                    ExitFullScreen();
                    break;
                case "windowClose":
                    Close();
                    break;
                case "windowDrag":
                    BeginWindowDrag();
                    break;
                case "setTopmost":
                    HandleSetTopmost(root);
                    break;
                case "setHotkeys":
                    HandleSetHotkeys(root);
                    break;
                default:
                    Enqueue(new UiCommandEvent(type, root.Clone()));
                    break;
            }
        }
        catch (Exception ex)
        {
            SendNotice("error", "界面消息处理失败：" + ex.Message);
        }
    }

    private void HandleSetTopmost(JsonElement root)
    {
        var enabled = root.TryGetProperty("enabled", out var value) && value.ValueKind == JsonValueKind.True;
        TopMost = enabled;
        UpdateSettings(s => s.Topmost = enabled);
        Enqueue(new UiCommandEvent("sync", root.Clone()));
    }

    private void HandleSetHotkeys(JsonElement root)
    {
        var hasPrev = TryReadCapture(root, "prev", out var prevCapture, out var prevError);
        var hasNext = TryReadCapture(root, "next", out var nextCapture, out var nextError);
        if (!hasPrev || !hasNext)
        {
            SendHotkeyResult(false, !string.IsNullOrEmpty(prevError) ? prevError : nextError);
            return;
        }

        if (!HotkeyService.TryBuild(prevCapture.Code, prevCapture.Ctrl, prevCapture.Alt,
                prevCapture.Shift, prevCapture.Win, out var newPrev, out prevError) ||
            !HotkeyService.TryBuild(nextCapture.Code, nextCapture.Ctrl, nextCapture.Alt,
                nextCapture.Shift, nextCapture.Win, out var newNext, out nextError))
        {
            SendHotkeyResult(false, !string.IsNullOrEmpty(prevError) ? prevError : nextError);
            return;
        }

        if (newPrev.Modifiers == newNext.Modifiers && newPrev.VirtualKey == newNext.VirtualKey)
        {
            SendHotkeyResult(false, "上一句和下一句不能使用同一个快捷键。");
            return;
        }

        HotkeyBinding oldPrev, oldNext;
        lock (_settingsLock)
        {
            oldPrev = Copy(_settings.Prev);
            oldNext = Copy(_settings.Next);
        }

        UnregisterHotkeys();
        var prevOk = TryRegisterRaw(HotkeyPrevId, newPrev, out var registerError);
        var nextOk = false;
        if (prevOk)
            nextOk = TryRegisterRaw(HotkeyNextId, newNext, out registerError);
        if (!prevOk || !nextOk)
        {
            UnregisterHotkeys();
            TryRegisterRaw(HotkeyPrevId, oldPrev, out _);
            TryRegisterRaw(HotkeyNextId, oldNext, out _);
            _hotkeyError = "快捷键注册失败：" + registerError;
            SendHotkeyResult(false, "这个组合键可能已被系统或其他程序占用，请换一个组合键。");
            Enqueue(new UiCommandEvent("sync", root.Clone()));
            return;
        }

        UpdateSettings(s =>
        {
            s.Prev = Copy(newPrev);
            s.Next = Copy(newNext);
        });
        _hotkeyError = null;
        SendHotkeyResult(true, "");
        SendNotice("success", $"快捷键已保存：上一句 {HotkeyService.Label(newPrev)}，下一句 {HotkeyService.Label(newNext)}");
        Enqueue(new UiCommandEvent("sync", root.Clone()));
    }

    private static bool TryReadCapture(JsonElement root, string name, out HotkeyCapture capture, out string error)
    {
        capture = new HotkeyCapture();
        error = "";
        if (!root.TryGetProperty(name, out var element) || element.ValueKind != JsonValueKind.Object ||
            !element.TryGetProperty("code", out var codeElement) || codeElement.ValueKind != JsonValueKind.String)
        {
            error = "快捷键数据不完整，请重新录入。";
            return false;
        }
        capture.Code = codeElement.GetString() ?? "";
        capture.Ctrl = GetBool(element, "ctrl");
        capture.Alt = GetBool(element, "alt");
        capture.Shift = GetBool(element, "shift");
        capture.Win = GetBool(element, "win");
        return true;
    }

    private void SendHotkeyResult(bool ok, string error) =>
        PostToWeb(new { type = "hotkeyResult", ok, error });

    private void SendNotice(string kind, string message)
    {
        var now = DateTime.UtcNow;
        if (kind == "error" && message == _lastNotice && (now - _lastNoticeUtc).TotalSeconds < 3) return;
        _lastNotice = message;
        _lastNoticeUtc = now;
        PostToWeb(new { type = "notice", kind, message });
    }

    private static bool IsLocalFontRequestPage(string? url) =>
        string.Equals(url, "https://appassets.local/index.html", StringComparison.OrdinalIgnoreCase);

    // Only family names leave GDI+; no font file is read into or bundled with the UI.
    internal static string[] ReadLocalFontFamilies()
    {
        using var installed = new System.Drawing.Text.InstalledFontCollection();
        var names = new SortedSet<string>(StringComparer.CurrentCultureIgnoreCase);
        var families = installed.Families;
        try
        {
            foreach (var family in families)
            {
                var name = family.Name;
                if (!string.IsNullOrWhiteSpace(name) && name.Length <= 128 &&
                    name[0] != '@' && !name.Any(char.IsControl))
                    names.Add(name);
            }
        }
        finally
        {
            foreach (var family in families) family.Dispose();
        }
        return names.ToArray();
    }

    private async Task ReportLocalFontsAsync()
    {
        if (_listingLocalFonts || _closing || !_webReady) return;
        _listingLocalFonts = true;
        string[] families = [];
        var available = false;
        try
        {
            families = await Task.Run(ReadLocalFontFamilies);
            available = true;
        }
        catch (Exception)
        {
            // A failed inventory is not evidence that a saved font was uninstalled.
        }
        finally { _listingLocalFonts = false; }
        if (_refreshLocalFonts)
        {
            _refreshLocalFonts = false;
            await ReportLocalFontsAsync();
            return;
        }
        if (!_closing && !IsDisposed && IsLocalFontRequestPage(_webView.Source?.AbsoluteUri))
            PostToWeb(new { type = "localFonts", available, families });
    }

    private void PostToWeb(object message)
    {
        if (!_webReady || _closing || IsDisposed) return;
        if (InvokeRequired)
        {
            try
            {
                BeginInvoke(new Action(() => PostToWeb(message)));
            }
            catch
            {
                // Form is disappearing.
            }
            return;
        }

        try
        {
            var json = JsonSerializer.Serialize(message, JsonOptions);
            _webView.CoreWebView2?.PostWebMessageAsJson(json);
        }
        catch
        {
            // WebView may be navigating or shutting down.
        }
    }

    private void Enqueue(HostEvent evt)
    {
        _events.Writer.TryWrite(evt);
        SignalWake();
    }

    private void SignalWake()
    {
        try { _wake.Release(); } catch (SemaphoreFullException) { /* already signalled */ }
    }

    private void UpdateSettings(Action<AppSettings> update)
    {
        lock (_settingsLock)
        {
            update(_settings);
            _store.Save(_settings);
        }
    }

    private static HotkeyBinding Copy(HotkeyBinding binding) =>
        new() { Modifiers = binding.Modifiers, VirtualKey = binding.VirtualKey };

    // ------------------------------------------------------------------------------------
    // Global hotkeys (must be registered/unregistered on the UI thread)
    // ------------------------------------------------------------------------------------

    private void RegisterInitialHotkeys()
    {
        HotkeyBinding prev, next;
        lock (_settingsLock)
        {
            prev = Copy(_settings.Prev);
            next = Copy(_settings.Next);
        }

        string? error = null;
        if (!TryRegisterRaw(HotkeyPrevId, prev, out var prevError))
            error = $"上一句快捷键（{HotkeyService.Label(prev)}）注册失败：{prevError}";
        if (!TryRegisterRaw(HotkeyNextId, next, out var nextError))
            error ??= $"下一句快捷键（{HotkeyService.Label(next)}）注册失败：{nextError}";
        _hotkeyError = error;
    }

    private bool TryRegisterRaw(int id, HotkeyBinding binding, out string error)
    {
        error = "";
        var modifiers = binding.Modifiers & (HotkeyService.ModAlt | HotkeyService.ModControl |
                                             HotkeyService.ModShift | HotkeyService.ModWin);
        if (NativeMethods.RegisterHotKey(Handle, id, modifiers | HotkeyService.ModNoRepeat, binding.VirtualKey))
            return true;
        if (NativeMethods.RegisterHotKey(Handle, id, modifiers, binding.VirtualKey))
            return true;
        error = new Win32Exception(Marshal.GetLastWin32Error()).Message;
        return false;
    }

    private void UnregisterHotkeys()
    {
        if (IsHandleCreated)
        {
            NativeMethods.UnregisterHotKey(Handle, HotkeyPrevId);
            NativeMethods.UnregisterHotKey(Handle, HotkeyNextId);
        }
    }

    // ------------------------------------------------------------------------------------
    // Monitor loop
    // ------------------------------------------------------------------------------------

    private async Task MonitorLoopAsync(CancellationToken cancellationToken)
    {
        try
        {
            _snapshot = await _smtc.PollAsync(cancellationToken);
            while (!cancellationToken.IsCancellationRequested)
            {
                while (_events.Reader.TryRead(out var evt))
                {
                    await HandleEventAsync(evt, cancellationToken);
                    if (cancellationToken.IsCancellationRequested) break;
                }
                if (cancellationToken.IsCancellationRequested) break;

                try
                {
                    _snapshot = await _smtc.PollAsync(cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _snapshot = Disconnected();
                    SendNotice("error", "读取 QQ 音乐播放状态失败：" + ex.Message);
                }

                try
                {
                    await AfterPollAsync(cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    SendNotice("error", "后台处理失败：" + ex.Message);
                }

                var delay = GetPollDelay();
                try
                {
                    await _wake.WaitAsync(delay, cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }
        catch (OperationCanceledException)
        {
            // normal shutdown
        }
        catch (Exception ex)
        {
            SendNotice("error", "后台监控线程异常：" + ex.Message);
        }
    }

    private int GetPollDelay()
    {
        if (_engine.CountdownActive) return 55;
        if (_snapshot.Connected && _snapshot.IsPlaying) return 50;
        if (_snapshot.Connected) return 180;
        return 450;
    }

    private async Task AfterPollAsync(CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        HandleTrackChange(now);

        var present = PresentSnapshot(_snapshot, now);
        var actions = _engine.Tick(present, now);
        await ExecuteActionsAsync(actions, present, cancellationToken);

        if (_lyricsStatus != "ready" && !_scanInFlight && NeedsLyricsScan(now))
            StartLyricsScan(cancellationToken);

        await PushStateAsync(_snapshot, DateTime.UtcNow);
    }

    /// <summary>
    /// The monitor loop may run a few milliseconds after the SMTC poll. Advance the
    /// capture-time estimate to now before using it for boundaries, cursor, and UI state.
    /// </summary>
    private static PlaybackSnapshot PresentSnapshot(PlaybackSnapshot snapshot, DateTime now)
    {
        if (!snapshot.Connected) return snapshot;
        var position = PlaybackPositionEstimator.Advance(snapshot, now);
        return position == snapshot.PositionMs
            ? snapshot
            : snapshot.WithPosition(position, now);
    }

    private void HandleTrackChange(DateTime now)
    {
        var connected = _snapshot.Connected && !string.IsNullOrWhiteSpace(_snapshot.Title);
        var key = connected ? MakeTrackKey(_snapshot) : "";
        if (key == _trackKey && PlaybackTrackSafety.DurationMatches(_trackDurationMs, _snapshot.DurationMs))
        {
            if (connected && _snapshot.DurationMs > 0) _trackDurationMs = _snapshot.DurationMs;
            return;
        }

        _trackKey = key;
        _trackDurationMs = connected ? _snapshot.DurationMs : 0;
        _trackGeneration++;
        CancelCurrentScan();
        _scanAttempts = 0;
        _lyricsNote = null;
        _lyrics = null;
        _lyricsHasSecondary = false;
        _nextScanAt = now;

        if (!connected)
        {
            _lyricsStatus = "idle";
            _engine.SetLyrics(null);
            PostToWeb(new { type = "lyricsCleared", trackKey = "", trackGeneration = _trackGeneration, durationMs = _trackDurationMs });
            return;
        }

        if (_lyricsCache.TryGet(key, _trackDurationMs, out var cached))
        {
            _lyrics = cached;
            _lyricsHasSecondary = cached.HasSecondary;
            _lyricsStatus = "ready";
            _engine.SetLyrics(cached);
            PostToWeb(new { type = "lyrics", trackKey = key, trackGeneration = _trackGeneration, durationMs = _trackDurationMs, lyrics = cached });
        }
        else
        {
            _lyricsStatus = "scanning";
            _engine.SetLyrics(null);
            PostToWeb(new { type = "lyricsCleared", trackKey = key, trackGeneration = _trackGeneration, durationMs = _trackDurationMs });
        }
    }

    private static string MakeTrackKey(PlaybackSnapshot snapshot) =>
        LyricsSelector.Normalize(snapshot.Title) + "|" +
        LyricsSelector.Normalize(snapshot.Artist) + "|" +
        LyricsSelector.Normalize(snapshot.Album);

    private bool NeedsLyricsScan(DateTime now)
    {
        if (!_snapshot.Connected || string.IsNullOrWhiteSpace(_snapshot.Title) || _trackKey.Length == 0)
            return false;
        if (_lyricsStatus == "ready" || _scanInFlight) return false;
        return now >= _nextScanAt;
    }

    private void StartLyricsScan(CancellationToken cancellationToken)
    {
        if (_scanInFlight) return;
        if (_scanCts is not null)
        {
            try { _scanCts.Cancel(); } catch { /* ignore */ }
            _scanCts.Dispose();
            _scanCts = null;
        }

        var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _scanCts = linked;
        _scanInFlight = true;
        var scanId = ++_scanId;
        var title = _snapshot.Title;
        var artist = _snapshot.Artist;
        var album = _snapshot.Album;
        var durationMs = _snapshot.DurationMs;
        var trackKey = _trackKey;
        var generation = _trackGeneration;
        var token = linked.Token;

        _ = Task.Run(() =>
        {
            QrcScanResult result;
            try
            {
                result = _reader.Scan(title, artist, token);
                if (result.Lyrics is not null && !token.IsCancellationRequested)
                {
                    _cacheReader.AttachCompanion(result.Lyrics, title, artist, album, durationMs, token);
                    if (result.Lyrics.Variant != "original")
                    {
                        // Memory can temporarily contain only an auxiliary QRC (for
                        // example a romanization whose metadata outranks a compilation
                        // original). Let the filename-labelled disk copy recover the
                        // real original before accepting a derived-only document.
                        var cacheOriginal = _cacheReader.Scan(title, artist, album, durationMs, token);
                        if (cacheOriginal.Lyrics is { Variant: "original" })
                            result = cacheOriginal;
                    }
                }
                if (result.Lyrics is null && !result.Cancelled && !token.IsCancellationRequested)
                {
                    var memoryError = result.Error;
                    var cacheResult = _cacheReader.Scan(title, artist, album, durationMs, token);
                    if (cacheResult.Lyrics is not null)
                    {
                        result = cacheResult;
                    }
                    else
                    {
                        var details = string.Join("；", new[] { memoryError, cacheResult.Error }
                            .Where(x => !string.IsNullOrWhiteSpace(x)));
                        result = new QrcScanResult
                        {
                            Blocks = result.Blocks + cacheResult.Blocks,
                            Candidates = result.Candidates + cacheResult.Candidates,
                            BytesScanned = result.BytesScanned,
                            Error = "未在 QQ 音乐内存或本地 QRC 缓存中找到可用的逐词歌词" +
                                    (details.Length > 0 ? "：" + details : ""),
                        };
                    }
                }
            }
            catch (OperationCanceledException)
            {
                result = new QrcScanResult { Cancelled = true };
            }
            catch (Exception ex)
            {
                result = new QrcScanResult { Error = ex.Message };
            }

            _events.Writer.TryWrite(new LyricsScanDoneEvent(scanId, generation, trackKey, result));
            SignalWake();
        }, CancellationToken.None);
    }

    private void CancelCurrentScan()
    {
        if (_scanCts is not null)
        {
            try { _scanCts.Cancel(); } catch { /* ignore */ }
            _scanCts.Dispose();
            _scanCts = null;
        }
        _scanInFlight = false;
        _scanId++;
    }

    // ------------------------------------------------------------------------------------
    // Events & commands
    // ------------------------------------------------------------------------------------

    private async Task HandleEventAsync(HostEvent evt, CancellationToken cancellationToken)
    {
        switch (evt)
        {
            case UiCommandEvent command:
                await HandleUiCommandAsync(command, cancellationToken);
                break;
            case HotkeyEvent hotkey:
                await NavigateSentenceAsync(hotkey.Which == "prev" ? -1 : 1, cancellationToken);
                break;
            case LyricsScanDoneEvent scanDone:
                HandleScanDone(scanDone);
                break;
        }
    }

    private async Task<PlaybackSnapshot> RequireCurrentTrackAsync(
        PlaybackSnapshot expected, CancellationToken cancellationToken)
    {
        var current = await _smtc.PollAsync(cancellationToken);
        _snapshot = current;
        var expectedKey = expected.Connected ? MakeTrackKey(expected) : "";
        var currentKey = current.Connected ? MakeTrackKey(current) : "";
        if (!PlaybackTrackSafety.Matches(expectedKey, expected.DurationMs, currentKey, current.DurationMs) ||
            !PlaybackTrackSafety.Matches(_trackKey, _trackDurationMs, currentKey, current.DurationMs))
        {
            HandleTrackChange(DateTime.UtcNow);
            throw new TrackChangedException();
        }
        if (current.DurationMs > 0) _trackDurationMs = current.DurationMs;
        return current;
    }

    private async Task<PlaybackSnapshot?> ReadUiTrackAsync(JsonElement payload, CancellationToken cancellationToken)
    {
        if (!_snapshot.Connected ||
            !payload.TryGetProperty("trackKey", out var key) || key.ValueKind != JsonValueKind.String ||
            key.GetString() != _trackKey ||
            (payload.TryGetProperty("trackGeneration", out _) &&
                (!TryGetInt(payload, "trackGeneration", out var generation) || generation != _trackGeneration)) ||
            (TryGetLong(payload, "durationMs", out var duration) &&
                !PlaybackTrackSafety.DurationMatches(_trackDurationMs, duration)))
            return null;

        return await RequireCurrentTrackAsync(_snapshot, cancellationToken);
    }

    private async Task NavigateSentenceAsync(int delta, CancellationToken cancellationToken, PlaybackSnapshot? current = null)
    {
        if (_lyrics is null)
        {
            SendNotice("info", "逐词歌词尚未就绪。");
            return;
        }
        try
        {
            current ??= await RequireCurrentTrackAsync(_snapshot, cancellationToken);
            var actions = _engine.SkipSentence(delta, current, DateTime.UtcNow);
            await ExecuteActionsAsync(actions, current, cancellationToken);
        }
        catch (TrackChangedException)
        {
            // A queued shortcut must not seek into a different song.
        }
    }

    private async Task HandleUiCommandAsync(UiCommandEvent command, CancellationToken cancellationToken)
    {
        try
        {
            var now = DateTime.UtcNow;
            switch (command.Type)
            {
                case "sync":
                    SendLyricsIfReady();
                    await PushStateAsync(_snapshot, now, full: true);
                    break;
                case "togglePlay":
                {
                    if (_snapshot.Connected)
                    {
                        // Legacy control callers without a visible identity still validate the
                        // snapshot before applying their intent.
                        var current = command.Payload.TryGetProperty("trackKey", out _)
                            ? await ReadUiTrackAsync(command.Payload, cancellationToken)
                            : await RequireCurrentTrackAsync(_snapshot, cancellationToken);
                        if (current is not null)
                            await ExecuteActionsAsync(_engine.TogglePlay(current), current, cancellationToken);
                    }
                    break;
                }

                case "seekPosition":
                {
                    if (TryGetLong(command.Payload, "positionMs", out var seekPosition) &&
                        TryGetLong(command.Payload, "durationMs", out var seekDuration) &&
                        await ReadUiTrackAsync(command.Payload, cancellationToken) is { DurationMs: > 0 } current &&
                        seekDuration == current.DurationMs)
                        await ExecuteActionsAsync(_engine.SeekToPosition(seekPosition, current, DateTime.UtcNow),
                            current, cancellationToken);
                    break;
                }

                case "playSentence":
                {
                    if (!TryGetInt(command.Payload, "index", out var playIndex) ||
                        await ReadUiTrackAsync(command.Payload, cancellationToken) is not { } current ||
                        _lyrics is null || playIndex < 0 || playIndex >= _lyrics.Sentences.Count)
                        break;
                    var actions = _engine.SeekToSentence(playIndex, current, DateTime.UtcNow)
                        .Select(action => action.Kind == EngineActionKind.Seek
                            ? action with { PlayAfter = true, Reason = "browse-play-sentence" }
                            : action).ToArray();
                    await ExecuteActionsAsync(actions, current, cancellationToken);
                    break;
                }
                case "seekSentence":
                    if (TryGetInt(command.Payload, "index", out var index) &&
                        await ReadUiTrackAsync(command.Payload, cancellationToken) is { } sentenceTrack)
                        await ExecuteActionsAsync(
                            _engine.SeekToSentence(index, sentenceTrack, DateTime.UtcNow), sentenceTrack, cancellationToken);
                    break;
                case "seekWord":
                    if (TryGetInt(command.Payload, "sentenceIndex", out var sentenceIndex) &&
                        TryGetInt(command.Payload, "tokenIndex", out var tokenIndex) &&
                        await ReadUiTrackAsync(command.Payload, cancellationToken) is { } wordTrack)
                        await ExecuteActionsAsync(
                            _engine.SeekToWord(sentenceIndex, tokenIndex, wordTrack, DateTime.UtcNow),
                            wordTrack, cancellationToken);
                    break;
                case "prevSentence":
                case "nextSentence":
                    if (await ReadUiTrackAsync(command.Payload, cancellationToken) is { } navigationTrack)
                        await NavigateSentenceAsync(command.Type == "prevSentence" ? -1 : 1, cancellationToken, navigationTrack);
                    break;
                case "setLoop":
                {
                    if (await ReadUiTrackAsync(command.Payload, cancellationToken) is not { } current) break;
                    var enabled = GetBool(command.Payload, "enabled");
                    if (enabled && _lyrics is null) SendNotice("info", "逐词歌词尚未就绪。");
                    var actions = _engine.SetLoop(enabled, current, DateTime.UtcNow);
                    await ExecuteActionsAsync(actions, current, cancellationToken);
                    break;
                }
                case "setAutoPause":
                {
                    var enabled = GetBool(command.Payload, "enabled");
                    var actions = _engine.SetAutoPause(enabled, _snapshot, now);
                    UpdateSettings(s => s.AutoPauseEnabled = enabled);
                    await ExecuteActionsAsync(actions, _snapshot, cancellationToken);
                    break;
                }
                case "setPauseSeconds":
                {
                    if (TryGetDouble(command.Payload, "value", out var value))
                    {
                        var seconds = Math.Clamp(value, 1, 30);
                        _engine.SetPauseSeconds(seconds, now);
                        UpdateSettings(s => s.PauseSeconds = seconds);
                    }
                    break;
                }
                case "setBilingual":
                {
                    var enabled = GetBool(command.Payload, "enabled");
                    UpdateSettings(s => s.BilingualEnabled = enabled);
                    await PushStateAsync(_snapshot, now);
                    break;
                }
                case "retryLyrics":
                {
                    CancelCurrentScan();
                    _scanAttempts = 0;
                    _lyricsNote = null;
                    _nextScanAt = now;
                    if (!_snapshot.Connected)
                        SendNotice("info", "等待 QQ 音乐开始播放。");
                    else
                        _lyricsStatus = "scanning";
                    break;
                }
                case "setTopmost":
                case "setHotkeys":
                    // handled on the UI thread in OnWebMessageReceived
                    break;
            }
        }
        catch (TrackChangedException)
        {
            // The original command has been invalidated by a song change.
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            SendNotice("error", "操作失败：" + ex.Message);
        }
    }

    private void HandleScanDone(LyricsScanDoneEvent scanDone)
    {
        if (scanDone.ScanId != _scanId || scanDone.TrackKey != _trackKey ||
            scanDone.TrackGeneration != _trackGeneration)
            return;

        _scanInFlight = false;
        _scanCts?.Dispose();
        _scanCts = null;
        var result = scanDone.Result;
        if (result.Cancelled) return;

        var now = DateTime.UtcNow;
        if (result.Lyrics is { } document)
        {
            if (_lyrics is not null) document = LyricsRefresh.Choose(_lyrics, document);
            if (!ReferenceEquals(document, _lyrics) && document.Variant != "romanization") _phonetics.Annotate(document);
            document.TrackKey = _trackKey;
            _lyrics = document;
            _lyricsHasSecondary = document.HasSecondary;
            _lyricsCache.Put(_trackKey, _trackDurationMs, document);
            _lyricsStatus = "ready";
            _lyricsNote = null;
            _scanAttempts = 0;
            _engine.RefreshLyrics(document);
            PostToWeb(new { type = "lyrics", trackKey = _trackKey, trackGeneration = _trackGeneration, durationMs = _trackDurationMs, lyrics = document });
            return;
        }

        if (_lyrics is not null)
        {
            // A voluntary reload may arrive before an auxiliary track is ready.
            // Keep the original that was already visible. No background extraction.
            _lyricsStatus = "ready";
            _lyricsNote = null;
            return;
        }
        _scanAttempts++;
        _lyricsNote = result.Error ?? "未找到逐词歌词";
        if (_scanAttempts < 3)
        {
            _lyricsStatus = "scanning";
            _nextScanAt = now.AddMilliseconds(1200);
        }
        else
        {
            _lyricsStatus = "notfound";
            _nextScanAt = now.AddSeconds(10);
        }
    }

    private void SendLyricsIfReady()
    {
        if (_lyrics is { } document)
            PostToWeb(new { type = "lyrics", trackKey = _trackKey, trackGeneration = _trackGeneration, durationMs = _trackDurationMs, lyrics = document });
        else
            PostToWeb(new { type = "lyricsCleared", trackKey = _trackKey, trackGeneration = _trackGeneration, durationMs = _trackDurationMs });
    }

    private async Task ExecuteActionsAsync(
        IReadOnlyList<EngineAction> actions, PlaybackSnapshot snapshot, CancellationToken cancellationToken)
    {
        foreach (var action in actions)
        {
            try
            {
                await RequireCurrentTrackAsync(snapshot, cancellationToken);
                switch (action.Kind)
                {
                    case EngineActionKind.Play:
                        if (!await EnsurePlayingAsync(snapshot, cancellationToken))
                            SendNotice("error", "无法恢复 QQ 音乐播放，请手动点击播放。");
                        break;
                    case EngineActionKind.Pause:
                        if (!await EnsurePausedAsync(snapshot, cancellationToken))
                            SendNotice("error", "无法暂停 QQ 音乐，请检查客户端状态。");
                        break;
                    case EngineActionKind.Seek:
                    {
                        var targetSeconds = ClampSeekSecond(action.TargetMs, snapshot.DurationMs);
                        if (!action.PlayAfter)
                        {
                            await _smtc.PauseAsync();
                            await RequireCurrentTrackAsync(snapshot, cancellationToken);
                        }
                        if (!await QqMusicCli.SeekToSecondsAsync(targetSeconds, cancellationToken))
                        {
                            if (action.Reason == "seek-position") _engine.PositionSeekFailed(snapshot);
                            SendNotice("error", "跳转命令发送失败，请确认 QQ 音乐仍在运行。");
                            break;
                        }

                        if (action.PlayAfter)
                        {
                            await RequireCurrentTrackAsync(snapshot, cancellationToken);
                            // Do not block the monitor loop waiting for SMTC to publish the new
                            // position: QQ Music can take nearly a second to refresh timeline
                            // properties, which would make every loop restart feel sluggish.
                            // The engine suppresses stale-boundary handling until the target
                            // is reached (or its 5-second safety window expires).
                            if (!await EnsurePlayingAsync(snapshot, cancellationToken))
                                SendNotice("error", "跳转后无法恢复播放。");
                        }
                        else
                        {
                            // QQ Music's /seekto works in whole seconds and restarts playback. If
                            // the user was paused, let it play through the fractional remainder
                            // of the requested second, then pause exactly at the requested word/line.
                            await WaitForSeekEffectAsync(targetSeconds, snapshot, cancellationToken);
                            await WaitUntilPositionAtLeastAsync(action.TargetMs, snapshot, cancellationToken);
                            await RequireCurrentTrackAsync(snapshot, cancellationToken);
                            if (!await EnsurePausedAsync(snapshot, cancellationToken))
                                SendNotice("error", "跳转后无法保持暂停状态。");
                        }
                        break;
                    }
                }
            }
            catch (TrackChangedException)
            {
                return;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                if (action.Reason == "seek-position") _engine.PositionSeekFailed(snapshot);
                SendNotice("error", "播放控制失败：" + ex.Message);
            }
        }
    }

    private async Task<bool> EnsurePlayingAsync(PlaybackSnapshot expected, CancellationToken cancellationToken)
    {
        if (await _smtc.PlayAsync()) return true;
        await RequireCurrentTrackAsync(expected, cancellationToken);
        try
        {
            return await QqMusicCli.PlayAsync(cancellationToken);
        }
        catch
        {
            return false;
        }
    }

    private async Task<bool> EnsurePausedAsync(PlaybackSnapshot expected, CancellationToken cancellationToken)
    {
        if (await _smtc.PauseAsync()) return true;
        await RequireCurrentTrackAsync(expected, cancellationToken);
        try
        {
            return await QqMusicCli.PauseAsync(cancellationToken);
        }
        catch
        {
            return false;
        }
    }

    private static int ClampSeekSecond(long targetMs, long durationMs)
    {
        var seconds = (int)Math.Floor(Math.Max(0, targetMs) / 1000.0);
        if (durationMs > 0)
        {
            var maxSeconds = (int)Math.Floor(Math.Max(0, durationMs - 1) / 1000.0);
            seconds = Math.Clamp(seconds, 0, Math.Max(0, maxSeconds));
        }
        return seconds;
    }

    private async Task<bool> WaitForSeekEffectAsync(int targetSeconds, PlaybackSnapshot expected, CancellationToken cancellationToken)
    {
        var started = DateTime.UtcNow;
        var targetMs = targetSeconds * 1000.0;
        while ((DateTime.UtcNow - started).TotalMilliseconds < 1500)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await Task.Delay(60, cancellationToken);
            var sample = await RequireCurrentTrackAsync(expected, cancellationToken);
            if (Math.Abs(sample.PositionMs - targetMs) <= 1150) return true;
        }
        return false;
    }

    private async Task WaitUntilPositionAtLeastAsync(long targetMs, PlaybackSnapshot expected, CancellationToken cancellationToken)
    {
        var started = DateTime.UtcNow;
        while ((DateTime.UtcNow - started).TotalMilliseconds < 1800)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var sample = await RequireCurrentTrackAsync(expected, cancellationToken);
            if (sample.PositionMs >= targetMs - 30) return;
            await Task.Delay(40, cancellationToken);
        }
    }

    private Task PushStateAsync(PlaybackSnapshot snapshot, DateTime now, bool full = false)
    {
        if (!_webReady || _closing) return Task.CompletedTask;
        var display = PresentSnapshot(snapshot, now);
        var view = _engine.GetView(display, now);
        uint prevModifiers, prevKey, nextModifiers, nextKey;
        bool topmost, bilingualEnabled;
        lock (_settingsLock)
        {
            prevModifiers = _settings.Prev.Modifiers;
            prevKey = _settings.Prev.VirtualKey;
            nextModifiers = _settings.Next.Modifiers;
            nextKey = _settings.Next.VirtualKey;
            topmost = _settings.Topmost;
            bilingualEnabled = _settings.BilingualEnabled;
        }

        var metadata = new
        {
            snapshot.Status,
            snapshot.Title,
            snapshot.Artist,
            snapshot.Album,
            LyricsStatus = _lyricsStatus,
            LyricsNote = _lyricsNote,
            LyricsSource = _lyrics?.Source ?? "",
            LyricsVariant = _lyrics?.Variant ?? "",
            LyricsVariantLabel = _lyrics?.VariantLabel ?? "",
            TotalSentences = _lyrics?.Sentences.Count ?? 0,
            view.AutoPauseEnabled,
            PauseSeconds = Math.Round(view.PauseSeconds, 2),
            prevModifiers, prevKey, nextModifiers, nextKey,
            HotkeysError = _hotkeyError,
            topmost, bilingualEnabled,
            LyricsHasSecondary = _lyricsHasSecondary,
            LyricsSecondaryLabel = _lyrics?.SecondaryLabel ?? "",
            MtcError = _smtc.LastError ?? "",
        };

        var state = new Dictionary<string, object?>
        {
            ["type"] = "state",
            ["connected"] = snapshot.Connected,
            ["playing"] = snapshot.IsPlaying,
            ["positionMs"] = display.PositionMs,
            ["positionCapturedAtUtc"] = display.CapturedAtUtc,
            ["timelineUpdatedAtUtc"] = display.TimelineUpdatedAtUtc,
            ["playbackRate"] = display.PlaybackRate is double rate && double.IsFinite(rate) && rate > 0 ? (double?)rate : null,
            ["durationMs"] = snapshot.DurationMs,
            ["trackKey"] = _trackKey,
            ["trackGeneration"] = _trackGeneration,
            ["activeSentence"] = view.ActiveSentence,
            ["cursorSentence"] = view.CursorSentence,
            ["loopReplayPending"] = view.LoopReplayPending,
            ["loopReplayEpoch"] = view.LoopReplayEpoch,
            ["loopEnabled"] = view.LoopEnabled,
            ["loopSentence"] = view.LoopSentence,
            ["countdownActive"] = view.CountdownActive,
            ["countdownMode"] = view.CountdownMode,
            ["countdownRemainingMs"] = view.CountdownRemainingMs,
        };

        // Ready/sync sends a full initial snapshot. A sparse recovery keyframe
        // also repairs metadata if a WebView delivery was missed during navigation.
        var metadataTick = Environment.TickCount64;
        if (full || _lastStateMetadata is null || !_lastStateMetadata.Equals(metadata) ||
            metadataTick - _lastStateMetadataTick >= 3000)
        {
            state["status"] = metadata.Status;
            state["title"] = metadata.Title;
            state["artist"] = metadata.Artist;
            state["album"] = metadata.Album;
            state["lyricsStatus"] = metadata.LyricsStatus;
            state["lyricsNote"] = metadata.LyricsNote;
            state["lyricsSource"] = metadata.LyricsSource;
            state["lyricsVariant"] = metadata.LyricsVariant;
            state["lyricsVariantLabel"] = metadata.LyricsVariantLabel;
            state["totalSentences"] = metadata.TotalSentences;
            state["autoPauseEnabled"] = metadata.AutoPauseEnabled;
            state["pauseSeconds"] = metadata.PauseSeconds;
            state["hotkeys"] = new
            {
                prev = BuildHotkeyView(new HotkeyBinding { Modifiers = prevModifiers, VirtualKey = prevKey }),
                next = BuildHotkeyView(new HotkeyBinding { Modifiers = nextModifiers, VirtualKey = nextKey }),
            };
            state["hotkeysError"] = metadata.HotkeysError;
            state["topmost"] = topmost;
            state["bilingualEnabled"] = bilingualEnabled;
            state["lyricsHasSecondary"] = metadata.LyricsHasSecondary;
            state["lyricsSecondaryLabel"] = metadata.LyricsSecondaryLabel;
            state["mtcError"] = metadata.MtcError;
            state["appVersion"] = AppVersion;
            _lastStateMetadata = metadata;
            _lastStateMetadataTick = metadataTick;
        }
        PostToWeb(state);
        return Task.CompletedTask;
    }

    private static object BuildHotkeyView(HotkeyBinding binding) => new
    {
        label = HotkeyService.Label(binding),
        code = HotkeyService.CodeFor(binding.VirtualKey),
        ctrl = (binding.Modifiers & HotkeyService.ModControl) != 0,
        alt = (binding.Modifiers & HotkeyService.ModAlt) != 0,
        shift = (binding.Modifiers & HotkeyService.ModShift) != 0,
        win = (binding.Modifiers & HotkeyService.ModWin) != 0,
    };

    private static PlaybackSnapshot Disconnected() => new()
    {
        Connected = false,
        IsPlaying = false,
        Status = "none",
        CapturedAtUtc = DateTime.UtcNow,
    };

    private sealed class TrackChangedException : Exception { }

    private static bool GetBool(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;

    private static bool TryGetInt(JsonElement element, string name, out int value)
    {
        value = 0;
        if (!element.TryGetProperty(name, out var property)) return false;
        if (property.ValueKind == JsonValueKind.Number && property.TryGetInt32(out value)) return true;
        return property.ValueKind == JsonValueKind.String &&
               int.TryParse(property.GetString(), out value);
    }


    private static bool TryGetLong(JsonElement element, string name, out long value)
    {
        value = 0;
        return element.TryGetProperty(name, out var property) &&
               property.ValueKind == JsonValueKind.Number &&
               property.TryGetInt64(out value);
    }
    private static bool TryGetDouble(JsonElement element, string name, out double value)
    {
        value = 0;
        if (!element.TryGetProperty(name, out var property)) return false;
        if (property.ValueKind == JsonValueKind.Number && property.TryGetDouble(out value)) return true;
        return property.ValueKind == JsonValueKind.String &&
               double.TryParse(property.GetString(), System.Globalization.NumberStyles.Float,
                   System.Globalization.CultureInfo.InvariantCulture, out value);
    }

}

internal abstract record HostEvent;

internal sealed record UiCommandEvent(string Type, JsonElement Payload) : HostEvent;

internal sealed record HotkeyEvent(string Which) : HostEvent;

internal sealed record LyricsScanDoneEvent(
    int ScanId, int TrackGeneration, string TrackKey, QrcScanResult Result) : HostEvent;

internal sealed class HotkeyCapture
{
    public string Code { get; set; } = "";
    public bool Ctrl { get; set; }
    public bool Alt { get; set; }
    public bool Shift { get; set; }
    public bool Win { get; set; }
}
