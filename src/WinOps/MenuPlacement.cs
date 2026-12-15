// WinForms reanchors owned dropdowns in SetBoundsCore, ignoring managed Location assignments.
// Move only the displayed popup; preserve native sizing, z-order, activation and submenu direction.
using System.Runtime.InteropServices;

namespace WinOps;

internal static class MenuPlacement
{
    public static void AlignBottom(ToolStripMenuItem item, Action<string>? warning = null)
    {
        item.DropDown.Opened += (_, _) =>
        {
            var flyout = item.DropDown;
            flyout.BeginInvoke((Action)(() =>
            {
                if (flyout.IsDisposed || !flyout.Visible || item.Owner is not ToolStripDropDown owner || !owner.Visible) return;
                var workArea = Screen.FromRectangle(owner.Bounds).WorkingArea;
                var bounds = WindowGeometry.BottomAlignedFlyout(flyout.Bounds, owner.Bounds, workArea);
                // NOSIZE | NOZORDER | NOACTIVATE: change coordinates without disturbing menu focus.
                if (!SetWindowPos(flyout.Handle, 0, bounds.X, bounds.Y, 0, 0, 0x0015))
                    warning?.Invoke($"Could not align Actions submenu (Windows error {Marshal.GetLastWin32Error()}).");
            }));
        };
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
}
