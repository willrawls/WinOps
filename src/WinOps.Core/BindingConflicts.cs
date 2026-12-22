// Structural conflicts between declared bindings; never probes Windows registrations or live applications.
namespace WinOps;

public static class BindingConflicts
{
    public static bool Overlap(Binding first, Binding second)
    {
        if (first.Kind != second.Kind)
        {
            var mouse = first.Kind == TriggerKind.HotkeyMouse ? first : second.Kind == TriggerKind.HotkeyMouse ? second : null;
            var keyboard = first.Kind == TriggerKind.Hotkey ? first : second.Kind == TriggerKind.Hotkey ? second : null;
            return mouse?.Mouse is { VirtualKey: > 0 } gesture && keyboard != null &&
                keyboard.Keys.Any(key => key.Modifiers == gesture.Modifiers && key.VirtualKey == gesture.VirtualKey);
        }
        return first.Kind switch
        {
            TriggerKind.Hotkey => HotkeySequence.IsPrefix(first.Keys, second.Keys) || HotkeySequence.IsPrefix(second.Keys, first.Keys),
            TriggerKind.HotkeyMouse => first.Mouse!.Modifiers == second.Mouse!.Modifiers && first.Mouse.Button == second.Mouse.Button &&
                (first.Mouse.VirtualKey == second.Mouse.VirtualKey || first.Mouse.VirtualKey == 0 || second.Mouse.VirtualKey == 0),
            _ => false
        };
    }
}
