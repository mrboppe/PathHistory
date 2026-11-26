namespace PathHistory.Core;

[Flags]
public enum ShortcutModifiers : uint { None = 0, Alt = 1, Ctrl = 2, Shift = 4, Win = 8 }

// A global key combination. The modifier values match RegisterHotKey and the key is a Windows virtual-key code.
public readonly record struct Shortcut(ShortcutModifiers Modifiers, uint Key)
{
    public const string Help = "Use Ctrl, Alt or Win, optionally with Shift, and a letter, digit or F1–F11.";

    public static bool TryParse(string? gesture, out Shortcut shortcut, out string? error)
    {
        shortcut = default;
        error = Help;
        if (string.IsNullOrWhiteSpace(gesture) || gesture.Length > 32) return false;
        var parts = gesture.Split('+', StringSplitOptions.TrimEntries);
        var modifiers = ShortcutModifiers.None;
        foreach (var part in parts[..^1])
        {
            var flag = part.ToUpperInvariant() switch
            {
                "ALT" => ShortcutModifiers.Alt,
                "CTRL" or "CONTROL" => ShortcutModifiers.Ctrl,
                "SHIFT" => ShortcutModifiers.Shift,
                "WIN" or "WINDOWS" => ShortcutModifiers.Win,
                _ => ShortcutModifiers.None
            };
            if (flag == ShortcutModifiers.None || modifiers.HasFlag(flag)) return false;
            modifiers |= flag;
        }
        var key = parts[^1].ToUpperInvariant();
        var code = key.Length == 1 && char.IsAsciiLetterOrDigit(key[0]) ? key[0]
            : key.Length > 1 && key[0] == 'F' && int.TryParse(key[1..], out var function) && function is >= 1 and <= 11 ? 0x6fu + (uint)function : 0;
        if (code == 0 || (modifiers & (ShortcutModifiers.Alt | ShortcutModifiers.Ctrl | ShortcutModifiers.Win)) == 0) return false;
        shortcut = new(modifiers, code);
        error = null;
        return true;
    }

    public override string ToString()
    {
        var parts = new List<string>();
        if (Modifiers.HasFlag(ShortcutModifiers.Ctrl)) parts.Add("Ctrl");
        if (Modifiers.HasFlag(ShortcutModifiers.Alt)) parts.Add("Alt");
        if (Modifiers.HasFlag(ShortcutModifiers.Shift)) parts.Add("Shift");
        if (Modifiers.HasFlag(ShortcutModifiers.Win)) parts.Add("Win");
        parts.Add(Key is >= 0x70 and <= 0x7a ? "F" + (Key - 0x6f) : ((char)Key).ToString());
        return string.Join('+', parts);
    }
}
