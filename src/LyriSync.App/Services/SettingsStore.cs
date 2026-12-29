using System.Text.Json;

namespace LyriSync.App.Services;

internal sealed class HotkeyBinding
{
    public uint Modifiers { get; set; }
    public uint VirtualKey { get; set; }
}

internal sealed class AppSettings
{
    public bool AutoPauseEnabled { get; set; }
    public double PauseSeconds { get; set; } = 5;
    public bool Topmost { get; set; }
    /// <summary>Show the translation/romanization line under the original lyric. On by default.</summary>
    public bool BilingualEnabled { get; set; } = true;
    public HotkeyBinding Prev { get; set; } = new() { Modifiers = HotkeyService.ModControl | HotkeyService.ModAlt, VirtualKey = HotkeyService.VkLeft };
    public HotkeyBinding Next { get; set; } = new() { Modifiers = HotkeyService.ModControl | HotkeyService.ModAlt, VirtualKey = HotkeyService.VkRight };
    public int WindowWidth { get; set; } = 1280;
    public int WindowHeight { get; set; } = 840;
}

internal sealed class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
    };

    private readonly object _gate = new();

    public SettingsStore()
    {
        var dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LyriSync");
        Directory.CreateDirectory(dir);
        FilePath = Path.Combine(dir, "settings.json");
    }

    public string FilePath { get; }

    public AppSettings Load()
    {
        lock (_gate)
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    var json = File.ReadAllText(FilePath);
                    var loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
                    if (loaded is not null)
                    {
                        loaded.Prev = Sanitize(loaded.Prev, HotkeyService.VkLeft);
                        loaded.Next = Sanitize(loaded.Next, HotkeyService.VkRight);
                        loaded.PauseSeconds = Math.Clamp(loaded.PauseSeconds, 1, 30);
                        loaded.WindowWidth = Math.Clamp(loaded.WindowWidth, 1040, 4000);
                        loaded.WindowHeight = Math.Clamp(loaded.WindowHeight, 680, 3000);
                        return loaded;
                    }
                }
            }
            catch
            {
                // Corrupted settings should never prevent starting the helper.
            }
            return new AppSettings();
        }
    }

    public void Save(AppSettings settings)
    {
        lock (_gate)
        {
            try
            {
                var json = JsonSerializer.Serialize(settings, JsonOptions);
                var temp = FilePath + ".tmp";
                File.WriteAllText(temp, json);
                File.Move(temp, FilePath, overwrite: true);
            }
            catch
            {
                // Settings are a convenience; an unwritable %LOCALAPPDATA% must not crash playback.
            }
        }
    }

    private static HotkeyBinding Sanitize(HotkeyBinding? binding, uint defaultKey)
    {
        if (binding is null || binding.VirtualKey is < 1 or > 254)
            return new HotkeyBinding { Modifiers = HotkeyService.ModControl | HotkeyService.ModAlt, VirtualKey = defaultKey };
        binding.Modifiers &= HotkeyService.ModAlt | HotkeyService.ModControl | HotkeyService.ModShift | HotkeyService.ModWin;
        return binding;
    }
}
