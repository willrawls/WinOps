// Reads accelerator labels from live native menus.
// Menu text is actual advertised application metadata, but custom or localized menus can still leave usage unverified.
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace WinOps;

// These are shortcuts advertised by live applications, never a list of assumed defaults.
public static class ObservedShortcuts
{
    public static string? Find(Hotkey key)
    {
        string? found = null;
        EnumWindows((window, _) =>
        {
            GetWindowThreadProcessId(window, out var pid);
            if (pid == Environment.ProcessId || !IsWindowVisible(window)) return true;
            var command = FindInMenu(GetMenu(window), key);
            if (command == null) return true;
            try { using var process = Process.GetProcessById((int)pid); found = $"{process.ProcessName}: {command}"; }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { return true; }
            return false;
        }, 0);
        return found;
    }

    // Bound recursive menu traversal to avoid malformed or unexpectedly deep application menus.
    public static string? FindInMenu(nint menu, Hotkey key)
    {
        var remaining = 10000;
        return Visit(menu, key, 0, ref remaining);
    }

    private static string? Visit(nint menu, Hotkey key, int depth, ref int remaining)
    {
        if (menu == 0 || depth > 16) return null;
        var count = Math.Min(GetMenuItemCount(menu), 2000);
        for (uint i = 0; i < count && remaining-- > 0; i++)
        {
            var text = new StringBuilder(1024);
            GetMenuString(menu, i, text, text.Capacity, 0x400);
            var label = text.ToString();
            var tab = label.LastIndexOf('\t');
            if (tab >= 0)
            {
                try
                {
                    var shortcut = string.Join('+', label[(tab + 1)..].Trim().Split('+', StringSplitOptions.TrimEntries).Select(token => token.ToUpperInvariant() switch
                    {
                        "PGUP" => "PageUp", "PGDN" => "PageDown", "DEL" => "Delete", "INS" => "Insert", _ => token
                    }));
                    if (Hotkey.Parse(shortcut) == key) return label[..tab].Replace("&", "") + " (" + label[(tab + 1)..].Trim() + ")";
                }
                catch (FormatException) { /* Unrecognized/localized labels cannot establish availability. */ }
            }
            var child = Visit(GetSubMenu(menu, (int)i), key, depth + 1, ref remaining);
            if (child != null) return child;
        }
        return null;
    }

    private delegate bool WindowCallback(nint window, nint parameter);
    [DllImport("user32.dll")] private static extern bool EnumWindows(WindowCallback callback, nint parameter);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint process);
    [DllImport("user32.dll")] private static extern nint GetMenu(nint window);
    [DllImport("user32.dll")] private static extern int GetMenuItemCount(nint menu);
    [DllImport("user32.dll")] private static extern nint GetSubMenu(nint menu, int position);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetMenuString(nint menu, uint item, StringBuilder text, int length, uint flags);
}
