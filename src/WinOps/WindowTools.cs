// Shared action-facing window queries. Native behavior remains in WinOps.dll, outside the pure test boundary.
using System.ComponentModel;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;

namespace WinOps;

public static class WindowTools
{
    public static bool IsApplicationWindow(nint window)
        => window != 0 && IsWindow(window) && window != GetDesktopWindow() && window != GetShellWindow();
    public static nint RequireApplicationWindow(nint window)
        => IsApplicationWindow(window) ? window : throw new InvalidOperationException("Select an application window first.");
    public static Rectangle GetBounds(nint window)
    {
        RequireApplicationWindow(window);
        if (!GetWindowRect(window, out var bounds)) throw new Win32Exception(Marshal.GetLastWin32Error(), "Cannot read window bounds; the window may have closed.");
        return Rectangle.FromLTRB(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom);
    }
    public static string GetTitle(nint window)
    {
        RequireApplicationWindow(window);
        // A blank title is valid. Native queries race closing windows, so callers should handle ordinary exceptions.
        var title = new StringBuilder(4096); GetWindowText(window, title, title.Capacity); return title.ToString();
    }
    public static uint GetProcessId(nint window)
    {
        RequireApplicationWindow(window);
        if (GetWindowThreadProcessId(window, out var id) == 0) throw new Win32Exception(Marshal.GetLastWin32Error());
        return id;
    }
    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool IsWindow(nint window);
    [DllImport("user32.dll")] private static extern nint GetDesktopWindow();
    [DllImport("user32.dll")] private static extern nint GetShellWindow();
    [DllImport("user32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GetWindowRect(nint window, out Rect rect);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(nint window, StringBuilder text, int length);
    [DllImport("user32.dll", SetLastError = true)] private static extern uint GetWindowThreadProcessId(nint window, out uint id);
}
