// WinForms chooses left/right based on available space; adjust only after it lays out the flyout.
namespace WinOps;

internal static class MenuPlacement
{
    public static void AlignBottom(ToolStripMenuItem item)
    {
        item.DropDown.Opened += (_, _) =>
        {
            var flyout = item.DropDown;
            // WinForms applies its default screen position after raising Opened. Queue the adjustment
            // on this same UI thread so the final framework placement cannot overwrite it.
            flyout.BeginInvoke((Action)(() =>
            {
                if (flyout.IsDisposed || !flyout.Visible || item.Owner is not ToolStripDropDown owner || !owner.Visible) return;
                var workArea = Screen.FromRectangle(owner.Bounds).WorkingArea;
                flyout.Location = WindowGeometry.BottomAlignedFlyout(flyout.Bounds, owner.Bounds, workArea).Location;
            }));
        };
    }
}
