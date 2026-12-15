// Parses advertised shortcut text without reading UI Automation elements or native menus.
namespace WinOps;

public static class ShortcutText
{
    public static string Normalize(string text) => string.Join('+', text.Trim().Split('+', StringSplitOptions.TrimEntries).Select(token => token.ToUpperInvariant() switch
    { "PGUP" => "PageUp", "PGDN" => "PageDown", "DEL" => "Delete", "INS" => "Insert", _ => token }));

    public static bool MatchesBinding(string text, Binding candidate)
    {
        // Semicolons separate alternatives; comma-separated multi-step chords are not single hotkeys.
        foreach (var alternative in text.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var normalized = Normalize(alternative);
            try
            {
                var key = Hotkey.Parse(normalized);
                if (candidate.Kind == TriggerKind.Hotkey && candidate.Hotkey == key) return true;
                if (candidate.Kind == TriggerKind.HotkeyMouse && candidate.Mouse is { VirtualKey: > 0 } mouse && key == new Hotkey(mouse.Modifiers, mouse.VirtualKey)) return true;
            }
            catch (FormatException) { /* Unrecognized/localized labels cannot establish availability. */ }
            if (candidate.Kind == TriggerKind.HotkeyMouse)
            {
                try { if (MouseGesture.Parse(normalized) == candidate.Mouse) return true; }
                catch (FormatException) { }
            }
        }
        return false;
    }

}
