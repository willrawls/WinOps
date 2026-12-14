using System.Text;

namespace WinOps;

public sealed record KeyAvailability(bool Available, string Message, string Details = "")
{
    public static KeyAvailability Check(string directory, Binding candidate, IReadOnlyList<Binding>? activeBindings = null)
    {
        try
        {
            var configured = ActionFiles.ReadBindings(directory, File.ReadAllText(Path.Combine(directory, "WinOps.config"), Encoding.UTF8));
            var mapped = configured.Concat(activeBindings ?? []).FirstOrDefault(binding => Conflicts(binding, candidate));
            if (mapped != null) return new(false, $"Already mapped to {mapped.ActionName}", mapped.ConfigLine);
            if (candidate.Kind == TriggerKind.Hotkey)
            {
                using var probe = new HotkeyWindow();
                probe.Apply([candidate]);
                return new(true, "Key is available for global registration", "Checked actual WinOps mappings and Windows global registration. Application-local shortcuts and keyboard hooks cannot all be discovered. Checked again when you create the trigger.");
            }
            if (candidate.Kind == TriggerKind.HotkeyMouse)
            {
                if (candidate.Mouse!.VirtualKey != 0)
                {
                    using var probe = new HotkeyWindow();
                    probe.Apply([new Binding(new Hotkey(candidate.Mouse.Modifiers, candidate.Mouse.VirtualKey), candidate.Text[..candidate.Text.LastIndexOf('+')], candidate.ActionName)]);
                    return new(true, "No WinOps conflict; keyboard part passed Windows check", "Checked actual overlapping WinOps bindings and Windows registration of the held keyboard key. Windows cannot verify whether another application handles the complete mouse combination.");
                }
                return new(true, "No WinOps conflict; external mouse use is unverified", "Checked actual overlapping WinOps mouse bindings. Windows has no exclusive mouse-shortcut registration/query API, so external mouse conflicts cannot be verified.");
            }
            throw new ArgumentException("Expected a keyboard or mouse combination.");
        }
        catch (Exception ex) { return new(false, "Key is unavailable", ex.Message); }
    }

    private static bool Conflicts(Binding first, Binding second)
    {
        if (first.Kind != second.Kind)
        {
            var mouse = first.Kind == TriggerKind.HotkeyMouse ? first : second.Kind == TriggerKind.HotkeyMouse ? second : null;
            var keyboard = first.Kind == TriggerKind.Hotkey ? first : second.Kind == TriggerKind.Hotkey ? second : null;
            return mouse?.Mouse is { VirtualKey: > 0 } gesture && keyboard != null &&
                keyboard.Hotkey.Modifiers == gesture.Modifiers && keyboard.Hotkey.VirtualKey == gesture.VirtualKey;
        }
        return first.Kind switch
        {
            TriggerKind.Hotkey => first.Hotkey == second.Hotkey,
            TriggerKind.HotkeyMouse => first.Mouse!.Modifiers == second.Mouse!.Modifiers && first.Mouse.Button == second.Mouse.Button &&
                (first.Mouse.VirtualKey == second.Mouse.VirtualKey || first.Mouse.VirtualKey == 0 || second.Mouse.VirtualKey == 0),
            _ => false
        };
    }
}
