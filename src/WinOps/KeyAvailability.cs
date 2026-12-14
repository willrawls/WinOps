using System.Text;

namespace WinOps;

public sealed record KeyAvailability(bool Available, string Message, string Details = "")
{
    public static KeyAvailability Check(string directory, Binding candidate, IReadOnlyList<Binding>? activeBindings = null)
    {
        try
        {
            var configured = ActionFiles.ReadBindings(directory, File.ReadAllText(Path.Combine(directory, "WinOps.config"), Encoding.UTF8));
            var mapped = configured.Concat(activeBindings ?? []).FirstOrDefault(binding => SameCombination(binding, candidate));
            if (mapped != null) return new(false, $"Already mapped to {mapped.ActionName}", mapped.ConfigLine);
            if (candidate.Kind == TriggerKind.Hotkey)
            {
                using var probe = new HotkeyWindow();
                probe.Apply([candidate]);
                var common = CommonShortcuts.Find(candidate.Hotkey);
                if (common != null)
                    return new(false, "Common shortcut conflict: " + common, "This combination is commonly handled by Windows or applications even when Windows allows global registration. Choose another combination. This is a known shortcut risk, not identification of the application currently using it.");
                return new(true, "Key is available for global registration", "No WinOps mapping, registered Windows hotkey, or known common shortcut conflict was found. Application-local shortcuts and keyboard hooks cannot all be discovered; another application may still use this combination. Checked again when you create the trigger.");
            }
            if (candidate.Kind == TriggerKind.HotkeyMouse)
                return new(true, "No WinOps mapping found (other apps unchecked)", "Mouse combinations cannot be reserved exclusively; shortcuts in other applications cannot be detected.");
            throw new ArgumentException("Expected a keyboard or mouse combination.");
        }
        catch (Exception ex) { return new(false, "Key is unavailable", ex.Message); }
    }

    private static bool SameCombination(Binding first, Binding second)
        => first.Kind == second.Kind && first.Kind switch
        {
            TriggerKind.Hotkey => first.Hotkey == second.Hotkey,
            TriggerKind.HotkeyMouse => first.Mouse == second.Mouse,
            _ => false
        };
}
