using System;
using System.ComponentModel;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using WinOps;

public sealed class CenterMouseOnWindow : IWinOpsAction
{
    public string Description => "Move the mouse pointer to the visible center of the foreground window, keeping it inside the monitor's working area.";
    public ActionCategory Category => ActionCategory.Mouse;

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
