namespace WinOps;

public sealed record EditorKey(string Label, string Token, bool NeedsShift = false);

/// <summary>Restricted US QWERTY editor choices. Runtime parsing keeps supporting legacy keys.</summary>
public static class EditorShortcut
{
    public static IReadOnlyList<EditorKey> Choices { get; } = Array.AsReadOnly(
        Enumerable.Range('A', 26).Concat(Enumerable.Range('0', 10)).Select(c => new EditorKey(((char)c).ToString(), ((char)c).ToString()))
        .Concat(new[] {
            new EditorKey("`", "Backtick"), new("~", "Backtick", true), new("!", "1", true), new("@", "2", true), new("#", "3", true),
            new("$", "4", true), new("%", "5", true), new("^", "6", true), new("&", "7", true), new("*", "8", true), new("(", "9", true), new(")", "0", true),
            new("-", "Minus"), new("_", "Minus", true), new("=", "Equals"), new("+", "Equals", true),
            new("[", "LeftBracket"), new("{", "LeftBracket", true), new("]", "RightBracket"), new("}", "RightBracket", true),
            new("\\", "Backslash"), new("|", "Backslash", true), new(";", "Semicolon"), new(":", "Semicolon", true),
            new("'", "Quote"), new("\"", "Quote", true), new(",", "Comma"), new("<", "Comma", true),
            new(".", "Period"), new(">", "Period", true), new("/", "Slash"), new("?", "Slash", true)
        }).ToArray());

    public static string Build(uint modifiers, IEnumerable<string> labels)
    {
        var selected = labels.ToArray();
        if (selected.Length is < 1 or > 3) throw new FormatException("Choose one to three keys.");
        var keys = selected.Select(label => Choices.FirstOrDefault(key => key.Label == label) ?? throw new FormatException("This key is not allowed in the shortcut editor: " + label)).ToArray();
        if (keys.Any(key => key.NeedsShift) && (modifiers & 4) == 0) throw new FormatException("The selected symbol requires Shift.");
        var names = new List<string>();
        if ((modifiers & 2) != 0) names.Add("Ctrl"); if ((modifiers & 4) != 0) names.Add("Shift");
        if ((modifiers & 1) != 0) names.Add("Alt"); if ((modifiers & 8) != 0) names.Add("Win");
        var result = string.Join('+', names.Concat(keys.Select(key => key.Token)));
        _ = HotkeySequence.Parse(result); return result;
    }
    public static EditorKey? ForKey(Hotkey key) => Choices.FirstOrDefault(choice => !choice.NeedsShift && Hotkey.Parse("Ctrl+" + choice.Token).VirtualKey == key.VirtualKey);
}
