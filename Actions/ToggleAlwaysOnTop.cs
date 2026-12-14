// Action source: the public class name must match this filename. The host constructs a fresh instance per invocation and catches ordinary execution exceptions.
using System; // Basic CLR types and time values.
using System.ComponentModel; // Win32Exception preserves useful native error information.
using System.Runtime.InteropServices; // Declare only the native APIs this action actually uses.
using WinOps; // The shared action contract and host-provided context services.

public sealed class ToggleAlwaysOnTop : IWinOpsAction
{
    // Cached for Run Action tooltips and Actions.md; keep this getter side-effect free.
    public string Description => "Pin or unpin the foreground window above other windows without moving or resizing it.";
    // Descriptive metadata; it does not limit which APIs the action can call.
    public ActionCategory Category => ActionCategory.Window;

    // Execute runs on the serialized worker. Use context.CopyText for STA clipboard work.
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
