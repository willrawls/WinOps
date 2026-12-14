// Action source: the public class name must match this filename. The host constructs a fresh instance per invocation and catches ordinary execution exceptions.
// Archived example: every file under Actions/Disabled is ignored until moved back to Actions.
using System; // Basic CLR types and time values.
using System.ComponentModel; // Win32Exception preserves useful native error information.
using System.Drawing;
using System.Runtime.InteropServices; // Declare only the native APIs this action actually uses.
using System.Windows.Forms; // Desktop geometry/input helpers; Execute itself has no UI message loop.
using WinOps; // The shared action contract and host-provided context services.

public sealed class CenterMouseOnWindow : IWinOpsAction
{
    // Cached for Run Action tooltips and Actions.md; keep this getter side-effect free.
    public string Description => "Move the mouse pointer to the visible center of the foreground window, keeping it inside the monitor's working area.";
    // Descriptive metadata; it does not limit which APIs the action can call.
    public ActionCategory Category => ActionCategory.Mouse;

    // Execute runs on the serialized worker. Use context.CopyText for STA clipboard work.
    public void Execute(ActionContext context)
    {
        if (context.ForegroundWindow == 0 || !GetWindowRect(context.ForegroundWindow, out var rect))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Select an application window first.");
        var visible = Rectangle.Intersect(Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom), Screen.FromHandle(context.ForegroundWindow).WorkingArea);
        if (visible.IsEmpty) return;
        Cursor.Position = new Point(visible.Left + visible.Width / 2, visible.Top + visible.Height / 2);
    }
    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll", SetLastError = true)] private static extern bool GetWindowRect(IntPtr window, out Rect rect);
}
