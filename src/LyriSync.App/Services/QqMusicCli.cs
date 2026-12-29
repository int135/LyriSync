using System.Diagnostics;
using Microsoft.Win32;

namespace LyriSync.App.Services;

/// <summary>
/// QQ Music's own single-instance command protocol. The small helper process sends
/// /seekto, /playcontrol, /forward or /rewind to the running client and exits.
/// This is the exact channel the client's Start menu/shortcut integration uses.
/// </summary>
internal static class QqMusicCli
{
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static string? _cachedExecutable;

    public static string? FindExecutable()
    {
        try
        {
            foreach (var process in Process.GetProcessesByName("QQMusic"))
            {
                using (process)
                {
                    try
                    {
                        var path = process.MainModule?.FileName;
                        if (!string.IsNullOrEmpty(path) && File.Exists(path))
                        {
                            _cachedExecutable = path;
                            return path;
                        }
                    }
                    catch
                    {
                        // 32-bit process metadata is not always readable; try the registry.
                    }
                }
            }
        }
        catch
        {
            // fall through to registry lookup
        }

        if (!string.IsNullOrEmpty(_cachedExecutable) && File.Exists(_cachedExecutable))
            return _cachedExecutable;

        foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
        {
            foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                try
                {
                    using var baseKey = RegistryKey.OpenBaseKey(hive, view);
                    using var uninstall = baseKey.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
                    if (uninstall is null) continue;
                    foreach (var name in uninstall.GetSubKeyNames())
                    {
                        using var key = uninstall.OpenSubKey(name);
                        var displayName = key?.GetValue("DisplayName") as string;
                        if (displayName is null ||
                            (!displayName.Contains("QQ音乐", StringComparison.OrdinalIgnoreCase) &&
                             !displayName.Contains("QQ Music", StringComparison.OrdinalIgnoreCase)))
                            continue;

                        var location = key?.GetValue("InstallLocation") as string;
                        if (!string.IsNullOrWhiteSpace(location))
                        {
                            var exe = Path.Combine(location.Trim().Trim('"'), "QQMusic.exe");
                            if (File.Exists(exe))
                            {
                                _cachedExecutable = exe;
                                return exe;
                            }
                        }

                        var uninstallString = key?.GetValue("UninstallString") as string;
                        var dir = string.IsNullOrWhiteSpace(uninstallString)
                            ? null
                            : Path.GetDirectoryName(uninstallString.Trim().Trim('"'));
                        if (!string.IsNullOrEmpty(dir))
                        {
                            var exe = Path.Combine(dir, "QQMusic.exe");
                            if (File.Exists(exe))
                            {
                                _cachedExecutable = exe;
                                return exe;
                            }
                        }
                    }
                }
                catch
                {
                    // try the next registry view
                }
            }
        }

        return null;
    }

    public static async Task<bool> SendCommandAsync(string command, CancellationToken cancellationToken)
    {
        await Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var executable = FindExecutable();
            if (string.IsNullOrEmpty(executable))
                throw new InvalidOperationException("未找到 QQMusic.exe，请确认 QQ 音乐 22.x 已安装并启动。");

            var startInfo = new ProcessStartInfo
            {
                FileName = executable,
                Arguments = command,
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
            };
            using var process = Process.Start(startInfo);
            if (process is null) return false;

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(6));
            try
            {
                await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
                return true;
            }
            catch (OperationCanceledException)
            {
                try
                {
                    if (!process.HasExited) process.Kill(entireProcessTree: false);
                }
                catch
                {
                    // ignore
                }
                cancellationToken.ThrowIfCancellationRequested();
                return false;
            }
        }
        finally
        {
            Gate.Release();
        }
    }

    public static Task<bool> SeekToSecondsAsync(int seconds, CancellationToken cancellationToken) =>
        SendCommandAsync($"/seekto '{seconds.ToString(System.Globalization.CultureInfo.InvariantCulture)}'", cancellationToken);

    public static Task<bool> PlayAsync(CancellationToken cancellationToken) =>
        SendCommandAsync("/playcontrol 'play'", cancellationToken);

    public static Task<bool> PauseAsync(CancellationToken cancellationToken) =>
        SendCommandAsync("/playcontrol 'pause'", cancellationToken);

    public static Task<bool> ForwardAsync(double seconds, CancellationToken cancellationToken) =>
        SendCommandAsync($"/forward '{seconds.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)}'", cancellationToken);

    public static Task<bool> RewindAsync(double seconds, CancellationToken cancellationToken) =>
        SendCommandAsync($"/rewind '{seconds.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)}'", cancellationToken);
}
