// A conservative list of likely shortcut conflicts, not evidence that an application currently owns a binding.
// Availability messages must preserve that distinction.
namespace WinOps;

/// <summary>Known shortcut risks, not an inventory of bindings in running applications.</summary>
public static class CommonShortcuts
{
    private static readonly Dictionary<Hotkey, string> Known = new()
    {
        [Hotkey.Parse("Ctrl+Equals")] = "Zoom in / application text formatting",
        [Hotkey.Parse("Ctrl+Shift+Equals")] = "Zoom in / application text formatting",
        [Hotkey.Parse("Ctrl+Minus")] = "Zoom out",
        [Hotkey.Parse("Ctrl+0")] = "Reset zoom",
        [Hotkey.Parse("Ctrl+A")] = "Select all",
        [Hotkey.Parse("Ctrl+C")] = "Copy",
        [Hotkey.Parse("Ctrl+V")] = "Paste",
        [Hotkey.Parse("Ctrl+X")] = "Cut",
        [Hotkey.Parse("Ctrl+Z")] = "Undo",
        [Hotkey.Parse("Ctrl+Y")] = "Redo",
        [Hotkey.Parse("Ctrl+S")] = "Save",
        [Hotkey.Parse("Ctrl+O")] = "Open",
        [Hotkey.Parse("Ctrl+P")] = "Print",
        [Hotkey.Parse("Ctrl+F")] = "Find",
        [Hotkey.Parse("Ctrl+N")] = "New document/window",
        [Hotkey.Parse("Ctrl+T")] = "New tab",
        [Hotkey.Parse("Ctrl+W")] = "Close document/tab",
        [Hotkey.Parse("Ctrl+Tab")] = "Next tab",
        [Hotkey.Parse("Ctrl+Shift+Tab")] = "Previous tab",
        [Hotkey.Parse("Alt+Tab")] = "Switch applications",
        [Hotkey.Parse("Alt+F4")] = "Close window",
        [Hotkey.Parse("Ctrl+Shift+Escape")] = "Task Manager",
        [Hotkey.Parse("Ctrl+Alt+Delete")] = "Windows security screen",
        [Hotkey.Parse("Win+L")] = "Lock Windows",
        [Hotkey.Parse("Win+Equals")] = "Magnifier zoom in",
        [Hotkey.Parse("Win+Shift+Equals")] = "Magnifier zoom in",
        [Hotkey.Parse("Win+Minus")] = "Magnifier zoom out"
    };

    public static string? Find(Hotkey key) => Known.GetValueOrDefault(key);
}
