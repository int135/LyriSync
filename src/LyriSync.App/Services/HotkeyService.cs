using System.Globalization;
using System.Windows.Forms;

namespace LyriSync.App.Services;

internal static class HotkeyService
{
    public const uint ModAlt = 0x0001;
    public const uint ModControl = 0x0002;
    public const uint ModShift = 0x0004;
    public const uint ModWin = 0x0008;
    public const uint ModNoRepeat = 0x4000;

    public const uint VkLeft = 0x25;
    public const uint VkRight = 0x27;

    private static readonly Dictionary<string, uint> KeyCodes = BuildKeyCodes();

    public static bool TryBuild(
        string? code, bool ctrl, bool alt, bool shift, bool win,
        out HotkeyBinding binding, out string error)
    {
        binding = new HotkeyBinding();
        error = "";
        if (string.IsNullOrWhiteSpace(code) || !KeyCodes.TryGetValue(code, out var vk))
        {
            error = "无法识别这个按键，请换一个组合键。";
            return false;
        }

        // Do not let a binding steal ordinary typing: require Ctrl/Alt/Win, except F1–F24.
        var functionKey = vk is >= 0x70 and <= 0x87;
        var hasCommandModifier = ctrl || alt || win;
        if (!hasCommandModifier && !functionKey)
        {
            error = "为避免影响打字，请使用 Ctrl / Alt / Win 组合键，或单独使用 F1–F24。";
            return false;
        }

        var modifiers = 0u;
        if (ctrl) modifiers |= ModControl;
        if (alt) modifiers |= ModAlt;
        if (shift) modifiers |= ModShift;
        if (win) modifiers |= ModWin;
        binding = new HotkeyBinding { Modifiers = modifiers, VirtualKey = vk };
        return true;
    }

    public static string Label(HotkeyBinding binding)
    {
        var parts = new List<string>();
        if ((binding.Modifiers & ModControl) != 0) parts.Add("Ctrl");
        if ((binding.Modifiers & ModAlt) != 0) parts.Add("Alt");
        if ((binding.Modifiers & ModShift) != 0) parts.Add("Shift");
        if ((binding.Modifiers & ModWin) != 0) parts.Add("Win");
        parts.Add(KeyName(binding.VirtualKey));
        return string.Join(" + ", parts);
    }

    public static string CodeFor(uint vk)
    {
        foreach (var pair in KeyCodes)
        {
            if (pair.Value == vk) return pair.Key;
        }
        return "";
    }

    private static string KeyName(uint vk)
    {
        return vk switch
        {
            0x25 => "←",
            0x26 => "↑",
            0x27 => "→",
            0x28 => "↓",
            0x20 => "Space",
            0x0D => "Enter",
            0x09 => "Tab",
            0x21 => "PgUp",
            0x22 => "PgDn",
            0x24 => "Home",
            0x23 => "End",
            0x2D => "Insert",
            0x2E => "Delete",
            >= 0x41 and <= 0x5A => ((char)vk).ToString(),
            >= 0x30 and <= 0x39 => ((char)vk).ToString(),
            >= 0x70 and <= 0x87 => "F" + (vk - 0x70 + 1).ToString(CultureInfo.InvariantCulture),
            0xBA => ";",
            0xBB => "=",
            0xBC => ",",
            0xBD => "-",
            0xBE => ".",
            0xBF => "/",
            0xC0 => "`",
            0xDB => "[",
            0xDC => "\\",
            0xDD => "]",
            0xDE => "'",
            _ => new KeysConverter().ConvertToString((Keys)vk) ?? ("0x" + vk.ToString("X2")),
        };
    }

    private static Dictionary<string, uint> BuildKeyCodes()
    {
        var map = new Dictionary<string, uint>(StringComparer.Ordinal)
        {
            ["ArrowLeft"] = 0x25, ["ArrowUp"] = 0x26, ["ArrowRight"] = 0x27, ["ArrowDown"] = 0x28,
            ["Space"] = 0x20, ["Enter"] = 0x0D, ["Tab"] = 0x09, ["PageUp"] = 0x21, ["PageDown"] = 0x22,
            ["Home"] = 0x24, ["End"] = 0x23, ["Insert"] = 0x2D, ["Delete"] = 0x2E,
            ["Backquote"] = 0xC0, ["Minus"] = 0xBD, ["Equal"] = 0xBB, ["BracketLeft"] = 0xDB,
            ["BracketRight"] = 0xDD, ["Backslash"] = 0xDC, ["Semicolon"] = 0xBA, ["Quote"] = 0xDE,
            ["Comma"] = 0xBC, ["Period"] = 0xBE, ["Slash"] = 0xBF,
        };
        for (var i = 0; i < 26; i++) map["Key" + (char)('A' + i)] = (uint)(0x41 + i);
        for (var i = 0; i < 10; i++) map["Digit" + i] = (uint)(0x30 + i);
        for (var i = 1; i <= 24; i++) map["F" + i] = (uint)(0x70 + i - 1);
        for (var i = 0; i < 10; i++) map["Numpad" + i] = (uint)(0x60 + i);
        map["NumpadMultiply"] = 0x6A;
        map["NumpadAdd"] = 0x6B;
        map["NumpadSubtract"] = 0x6D;
        map["NumpadDecimal"] = 0x6E;
        map["NumpadDivide"] = 0x6F;
        return map;
    }
}
