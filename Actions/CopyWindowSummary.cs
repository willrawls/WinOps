// Action source: the public class name must match this filename. The host constructs a fresh instance per invocation and catches ordinary execution exceptions.
using System; // Basic CLR types and time values.
using System.ComponentModel; // Win32Exception preserves useful native error information.
using System.Diagnostics;
using System.Runtime.InteropServices; // Declare only the native APIs this action actually uses.
using System.Text; // Encoding.UTF8 and efficient string construction.
using System.Windows.Forms; // Desktop geometry/input helpers; Execute itself has no UI message loop.
using WinOps; // The shared action contract and host-provided context services.

public sealed class CopyWindowSummary : IWinOpsAction
{
    // Cached for Run Action tooltips and Actions.md; keep this getter side-effect free.
    public string Description => "Copy the foreground window's title, process, size, position, and current mouse coordinates to the clipboard for troubleshooting.";
    // Descriptive metadata; it does not limit which APIs the action can call.
    public ActionCategory Category => ActionCategory.Common;

    // Execute runs on the serialized worker. Use context.CopyText for STA clipboard work.
    public void Execute(ActionContext context)
    {
        var window = context.ForegroundWindow;
        if (window == 0 || !GetWindowRect(window, out var rect))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Select an application window first.");
        var title = new StringBuilder(2048); GetWindowText(window, title, title.Capacity);
        GetWindowThreadProcessId(window, out var processId);
        using var process = Process.GetProcessById((int)processId);
        var mouse = Cursor.Position;
        context.CopyText($"Window: {title}\nProcess: {process.ProcessName} ({processId})\nHandle: 0x{window:X}\nBounds: {rect.Left}, {rect.Top}; {rect.Right - rect.Left} x {rect.Bottom - rect.Top}\nMouse: {mouse.X}, {mouse.Y}");
        context.Notify("Window details copied to the clipboard.");
    }
    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll", SetLastError = true)] private static extern bool GetWindowRect(IntPtr window, out Rect rect);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr window, StringBuilder text, int length);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
}
