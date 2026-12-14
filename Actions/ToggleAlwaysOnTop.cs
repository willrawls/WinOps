using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using WinOps;

public sealed class ToggleAlwaysOnTop : IWinOpsAction
{
    public string Description => "Pin or unpin the foreground window above other windows without moving or resizing it.";
    public ActionCategory Category => ActionCategory.Window;

    public void Execute(ActionContext context)
    {
        var window = context.ForegroundWindow;
        if (window == 0 || !IsWindow(window)) throw new InvalidOperationException("Select an application window first.");
        var pinned = (GetWindowLong(window, -20) & 8) != 0;
        if (!SetWindowPos(window, new IntPtr(pinned ? -2 : -1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010))
            throw new Win32Exception(Marshal.GetLastWin32Error());
        context.Notify(pinned ? "Window unpinned." : "Window is now always on top.");
    }
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr window);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] private static extern int GetWindowLong(IntPtr window, int index);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
}
