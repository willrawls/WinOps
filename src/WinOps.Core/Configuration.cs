// Parses human-editable configuration into normalized key, mouse, and watch bindings.
// Virtual-key identities are independent of display labels and reject duplicates across aliases.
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
            "CAPSLOCK" => 0x14, "NUMLOCK" => 0x90, "SCROLLLOCK" => 0x91,
            "PRINTSCREEN" => 0x2C, "PAUSE" => 0x13,
            _ when key.Length == 1 && ((key[0] >= 'A' && key[0] <= 'Z') || char.IsAsciiDigit(key[0])) => key[0],
            _ when Regex.IsMatch(key, @"^F([1-9]|1[0-9]|2[0-4])$") => (uint)(0x6F + int.Parse(key[1..])),
            _ when Regex.IsMatch(key, @"^NUMPAD[0-9]$") => (uint)(0x60 + key[^1] - '0'),
            _ => throw new FormatException($"Invalid key '{parts[^1]}' in '{text}'.")
        };
        if (vk == 0x7B) throw new FormatException("F12 is reserved by Windows for debuggers.");
        return new Hotkey(modifiers, vk);
    }
}

public enum TriggerKind { Hotkey, HotkeyMouse, WatchFolder, WatchFile, Unbound }

public sealed record MouseGesture(uint Modifiers, uint VirtualKey, string Button)
{
    public static readonly string[] Buttons = ["LeftClick", "RightClick", "MiddleClick", "XButton1", "XButton2"];
    public static MouseGesture Parse(string text)
    {
        var split = text.LastIndexOf('+');
        if (split < 1) throw new FormatException("A mouse trigger requires modifiers plus a mouse button.");
        var button = Buttons.FirstOrDefault(b => b.Equals(text[(split + 1)..].Trim(), StringComparison.OrdinalIgnoreCase))
            ?? throw new FormatException("Expected LeftClick, RightClick, MiddleClick, XButton1, or XButton2.");
        var core = text[..split];
        var onlyModifiers = core.Split('+', StringSplitOptions.TrimEntries).All(p =>
            new[] { "CTRL", "CONTROL", "ALT", "SHIFT", "WIN", "WINDOWS" }.Contains(p.ToUpperInvariant()));
        var key = Hotkey.Parse(onlyModifiers ? core + "+F24" : core);
        return new MouseGesture(key.Modifiers, onlyModifiers ? 0 : key.VirtualKey, button);
    }

    public bool Matches(uint modifiers, string button, Func<uint, bool> isDown)
        => Modifiers == modifiers && Button == button && (VirtualKey == 0 || isDown(VirtualKey));
}

public sealed record Binding(Hotkey Hotkey, string Text, string ActionName)
{
    public TriggerKind Kind { get; init; }
    public bool HasTrigger => Kind != TriggerKind.Unbound;
    public int SourceLine { get; init; }
    public MouseGesture? Mouse { get; init; }
    public string? Path { get; init; }
    public IReadOnlyList<string> Arguments { get; init; } = [];
    public IReadOnlyList<Hotkey> Sequence { get; init; } = [];
    // Older callers constructing a single-key Binding keep their existing behavior.
    public IReadOnlyList<Hotkey> Keys => Sequence.Count == 0 ? new[] { Hotkey } : Sequence;
    public string ConfigLine => (Kind switch
    {
        TriggerKind.HotkeyMouse => "HotkeyMouse:", TriggerKind.WatchFolder => "WatchFolder:",
        TriggerKind.WatchFile => "WatchFile:", _ => ""
    }) + Text + "=" + new ActionCall(ActionName, Arguments).Text;
}

public static class Configuration
{
    public static IReadOnlyList<Binding> Parse(string content, bool validateWatchDuplicates = true)
    {
        var bindings = new List<Binding>();
        var errors = new List<string>();
        var seen = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var lines = content.Replace("\r", "").Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i].Trim();
            if (line.Length == 0 || line.StartsWith('#') || line.StartsWith(';')) continue;
            string? actionName = null;
            try
            {
                // The last separator before the action call preserves '=' as a key or in a watch path.
                var equals = ActionCall.Separator(line);
                if (equals < 0 || equals == line.Length - 1)
                    throw new FormatException("Expected Hotkey=ActionName or =ActionName for an unbound action.");
                var keyText = line[..equals].Trim();
                var callText = line[(equals + 1)..].Trim();
                actionName = callText.Split('(')[0].Trim();
                var call = ActionCall.Parse(callText);
                var action = actionName = call.Name;
                Binding binding;
                string identity;
                if (keyText.Length == 0)
                {
                    // An explicit manual-only declaration is validated like any other action reference.
                    // It has no key identity, so separate/repeated unbound entries never reserve key zero.
                    bindings.Add(new Binding(default, "", action) { Kind = TriggerKind.Unbound, SourceLine = i + 1, Arguments = call.Arguments });
                    continue;
                }
                if (keyText.StartsWith("HotkeyMouse:", StringComparison.OrdinalIgnoreCase))
                {
                    var text = keyText[12..].Trim();
                    var gesture = MouseGesture.Parse(text);
                    binding = new Binding(default, text, action) { Kind = TriggerKind.HotkeyMouse, Mouse = gesture };
                    identity = $"Mouse:{gesture.Modifiers}:{gesture.VirtualKey}:{gesture.Button}";
                }
                else if (keyText.StartsWith("WatchFolder:", StringComparison.OrdinalIgnoreCase) || keyText.StartsWith("WatchFile:", StringComparison.OrdinalIgnoreCase))
                {
                    var folder = keyText.StartsWith("WatchFolder:", StringComparison.OrdinalIgnoreCase);
                    var text = keyText[(folder ? 12 : 10)..].Trim().Trim('"');
                    var expanded = Environment.ExpandEnvironmentVariables(text);
                    if (!Path.IsPathFullyQualified(expanded)) throw new FormatException("Watch paths must be absolute paths.");
                    var path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(expanded));
                    binding = new Binding(default, text, action) { Kind = folder ? TriggerKind.WatchFolder : TriggerKind.WatchFile, Path = path };
                    identity = $"{binding.Kind}:{path}";
                }
                else
                {
                    var sequence = HotkeySequence.Parse(keyText);
                    binding = new Binding(sequence[0], keyText, action) { Sequence = sequence };
                    identity = "Key:" + string.Join("/", sequence.Select(key => $"{key.Modifiers}:{key.VirtualKey}"));
                }
                if (seen.TryGetValue(identity, out var previous) && (validateWatchDuplicates || binding.Kind is TriggerKind.Hotkey or TriggerKind.HotkeyMouse))
                    throw new FormatException($"Duplicate hotkey or watch trigger '{keyText}', already used by action '{previous}'.");
                seen.TryAdd(identity, action);
                if (binding.Kind == TriggerKind.Hotkey && bindings.FirstOrDefault(previous => previous.Kind == TriggerKind.Hotkey && BindingConflicts.Overlap(previous, binding)) is { } prefix)
                    throw new FormatException($"Ambiguous shortcut prefix '{keyText}', overlaps '{prefix.Text}' for action '{prefix.ActionName}' on line {prefix.SourceLine}.");
                bindings.Add(binding with { SourceLine = i + 1, Arguments = call.Arguments });
            }
            catch (Exception ex) when (ex is FormatException or ArgumentException or NotSupportedException)
            { errors.Add(ErrorText.ConfigLine(i + 1, actionName, ex.Message)); }
        }
        if (bindings.Count(binding => binding.Kind == TriggerKind.Hotkey) > 0xBFFF) errors.Add("Too many hotkey bindings.");
        if (errors.Count != 0) throw new FormatException(string.Join(Environment.NewLine, errors));
        return bindings;
    }
}
