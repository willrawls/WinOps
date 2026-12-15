// WinForms chooses left/right based on available space; adjust only after it lays out the flyout.
namespace WinOps;

internal static class MenuPlacement
{
    public static void AlignBottom(ToolStripMenuItem item)
    {
        item.DropDown.Opened += (_, _) =>
        {
            if (item.Owner is not ToolStripDropDown owner || !owner.Visible) return;
            var flyout = item.DropDown;
            var workArea = Screen.FromRectangle(owner.Bounds).WorkingArea;
            flyout.Location = WindowGeometry.BottomAlignedFlyout(flyout.Bounds, owner.Bounds, workArea).Location;
        };
    }
}
