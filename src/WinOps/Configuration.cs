using System.Text.RegularExpressions;

namespace WinOps;

public readonly record struct Hotkey(uint Modifiers, uint VirtualKey)
{
    public static Hotkey Parse(string text)
    {
        var parts = text.Split('+', StringSplitOptions.TrimEntries);
        if (parts.Length < 2 || parts.Any(string.IsNullOrEmpty))
            throw new FormatException($"Invalid hotkey '{text}': use modifiers plus one key, for example Ctrl+Alt+Equals.");
        uint modifiers = 0;
        foreach (var token in parts[..^1])
        {
            uint flag = token.ToUpperInvariant() switch
            {
                "ALT" => 1, "CTRL" or "CONTROL" => 2, "SHIFT" => 4, "WIN" or "WINDOWS" => 8,
                _ => throw new FormatException($"Invalid modifier '{token}' in '{text}'.")
            };
            if ((modifiers & flag) != 0) throw new FormatException($"Repeated modifier in '{text}'.");
            modifiers |= flag;
        }
        var key = parts[^1].ToUpperInvariant();
        uint vk = key switch
        {
            "=" or "EQUALS" or "OEMPLUS" => 0xBB, "MINUS" or "OEMMINUS" => 0xBD,
            "SPACE" => 0x20, "TAB" => 9, "ENTER" or "RETURN" => 13, "ESC" or "ESCAPE" => 27,
            "BACKSPACE" => 8, "DELETE" => 0x2E, "INSERT" => 0x2D, "HOME" => 0x24, "END" => 0x23,
            "PAGEUP" => 0x21, "PAGEDOWN" => 0x22, "LEFT" => 0x25, "UP" => 0x26, "RIGHT" => 0x27, "DOWN" => 0x28,
            "COMMA" => 0xBC, "PERIOD" => 0xBE, "SLASH" => 0xBF, "BACKSLASH" => 0xDC,
            "SEMICOLON" => 0xBA, "QUOTE" => 0xDE, "BACKTICK" => 0xC0,
            "LEFTBRACKET" => 0xDB, "RIGHTBRACKET" => 0xDD,
            _ when key.Length == 1 && ((key[0] >= 'A' && key[0] <= 'Z') || char.IsAsciiDigit(key[0])) => key[0],
            _ when Regex.IsMatch(key, @"^F([1-9]|1[0-9]|2[0-4])$") => (uint)(0x6F + int.Parse(key[1..])),
            _ when Regex.IsMatch(key, @"^NUMPAD[0-9]$") => (uint)(0x60 + key[^1] - '0'),
            _ => throw new FormatException($"Invalid key '{parts[^1]}' in '{text}'.")
        };
        if (vk == 0x7B) throw new FormatException("F12 is reserved by Windows for debuggers.");
        return new Hotkey(modifiers, vk);
    }
}

public sealed record Binding(Hotkey Hotkey, string Text, string ActionName);

public static class Configuration
{
    public static IReadOnlyList<Binding> Parse(string content)
    {
        var bindings = new List<Binding>();
        var errors = new List<string>();
        var seen = new HashSet<Hotkey>();
        var lines = content.Replace("\r", "").Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i].Trim();
            if (line.Length == 0 || line.StartsWith('#') || line.StartsWith(';')) continue;
            try
            {
                var equals = line.LastIndexOf('=');
                if (equals <= 0 || equals == line.Length - 1)
                    throw new FormatException("Expected Hotkey=ActionName.");
                var keyText = line[..equals].Trim();
                var action = line[(equals + 1)..].Trim();
                if (!Regex.IsMatch(action, @"^[A-Za-z_][A-Za-z0-9_]*$"))
                    throw new FormatException($"Invalid action name '{action}'. Use a C# class/file name without .cs.");
                var hotkey = Hotkey.Parse(keyText);
                if (!seen.Add(hotkey)) throw new FormatException($"Duplicate hotkey '{keyText}'.");
                bindings.Add(new Binding(hotkey, keyText, action));
            }
            catch (FormatException ex) { errors.Add($"WinOps.config({i + 1}): {ex.Message}"); }
        }
        if (bindings.Count > 0xBFFF) errors.Add("Too many hotkey bindings.");
        if (errors.Count != 0) throw new FormatException(string.Join(Environment.NewLine, errors));
        return bindings;
    }
}
