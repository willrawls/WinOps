// Combines WinOps mappings, native registration probes, advertised shortcuts, common risks and the startup UIA snapshot.
// No negative result proves that all private application shortcuts are unused.
using System.Text;

namespace WinOps;

public sealed record KeyAvailability(bool Available, string Message, string Details = "", bool IsLikely = false)
{
    public static async Task<KeyAvailability> CheckAsync(string directory, Binding candidate, IReadOnlyList<Binding>? activeBindings = null)
    {
        var result = Check(directory, candidate, activeBindings);
        return await WithAutomationAsync(candidate, result).ConfigureAwait(false);
    }

    public static async Task<KeyAvailability> WithAutomationAsync(Binding candidate, KeyAvailability result)
    {
        if (!result.Available && !result.IsLikely) return result;
        var automation = await AutomationShortcuts.FindAsync(candidate).ConfigureAwait(false);
        if (automation.Usage != null)
            return new(false, "Shortcut exposed by a running application (UI Automation)", automation.Usage + ". " + automation.Details);
        return result with { Details = result.Details + " " + automation.Details };
    }

    // Probe and immediately release native registrations; never keep a key reserved merely for a dialog preview.
    public static KeyAvailability Check(string directory, Binding candidate, IReadOnlyList<Binding>? activeBindings = null)
    {
        try
        {
            var configured = ActionFiles.ReadBindings(directory, File.ReadAllText(Path.Combine(directory, "WinOps.config"), Encoding.UTF8));
            var mapped = configured.Concat(activeBindings ?? []).FirstOrDefault(binding => Conflicts(binding, candidate));
            if (mapped != null) return new(false, $"Already mapped to {mapped.ActionName}", mapped.ConfigLine);
            var keyboard = candidate.Kind == TriggerKind.Hotkey ? candidate.Hotkey :
                candidate.Mouse is { VirtualKey: > 0 } mouse ? new Hotkey(mouse.Modifiers, mouse.VirtualKey) : default;
            if (keyboard.VirtualKey != 0 && ObservedShortcuts.Find(keyboard) is { } usage)
                return new(false, "Shortcut advertised by a running application", usage + ". Choose another key; a held keyboard shortcut can also run before a mouse click.");
            if (candidate.Kind == TriggerKind.Hotkey)
            {
                using var probe = new HotkeyWindow();
                probe.Apply([candidate]);
                if (CommonShortcuts.Find(keyboard) is { } common) return Likely(common);
                return new(true, "No conflict found; application usage unverified", "Checked WinOps mappings, Windows global registration, and shortcuts advertised in running applications' native menus. Private/local shortcuts, custom menus, closed applications, and keyboard hooks cannot all be discovered. This does not confirm the key is unused. Checked again when you create the trigger.");
            }
            if (candidate.Kind == TriggerKind.HotkeyMouse)
            {
                if (candidate.Mouse!.VirtualKey != 0)
                {
                    using var probe = new HotkeyWindow();
                    probe.Apply([new Binding(new Hotkey(candidate.Mouse.Modifiers, candidate.Mouse.VirtualKey), candidate.Text[..candidate.Text.LastIndexOf('+')], candidate.ActionName)]);
                    if (CommonShortcuts.Find(keyboard) is { } common) return Likely(common);
                    return new(true, "No conflict found; application/mouse usage unverified", "Checked WinOps bindings, Windows global registration and running applications' native menus for the held keyboard shortcut. Private shortcuts and the complete mouse combination cannot be verified.");
                }
                return new(true, "No WinOps conflict; external mouse use is unverified", "Checked actual overlapping WinOps mouse bindings. Windows has no exclusive mouse-shortcut registration/query API, so external mouse conflicts cannot be verified.");
            }
            throw new ArgumentException("Expected a keyboard or mouse combination.");
        }
        catch (Exception ex) { return new(false, "Key is unavailable", ex.Message); }
    }

    private static KeyAvailability Likely(string command) => new(false, "Likely in use — common shortcut",
        command + ". This is a common-shortcut list match, not a confirmed binding in a running application. Choose a less common combination. Other application usage remains unverified.", IsLikely: true);

    // A mouse held-key prefix can overlap a keyboard hotkey; a modifier-only mouse binding overlaps any held key for that same mouse button.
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
