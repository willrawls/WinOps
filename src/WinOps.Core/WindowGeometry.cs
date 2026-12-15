// Rectangle arithmetic only. System.Drawing.Primitives contains value types, not WinForms/GDI operations.
using System.Drawing;

namespace WinOps;

public static class WindowGeometry
{
    public static Rectangle MapToMonitor(Rectangle window, Rectangle source, Rectangle target, double dpiScale)
    {
        // Preserve relative position and physical size across different DPI/work areas, clamping oversized windows.
        var width = Math.Clamp((int)Math.Round(window.Width * dpiScale), 1, target.Width);
        var height = Math.Clamp((int)Math.Round(window.Height * dpiScale), 1, target.Height);
        var xRatio = Math.Clamp((window.Left - source.Left) / (double)Math.Max(1, source.Width - window.Width), 0, 1);
        var yRatio = Math.Clamp((window.Top - source.Top) / (double)Math.Max(1, source.Height - window.Height), 0, 1);
        return new Rectangle(target.Left + (int)Math.Round(xRatio * (target.Width - width)),
            target.Top + (int)Math.Round(yRatio * (target.Height - height)), width, height);
    }

    // Preserve Windows' horizontal opening direction, align the flyout's bottom with its owner,
    // then clamp against taskbars/negative-origin monitors. Oversized flyouts stay at the work-area origin.
    public static Rectangle BottomAlignedFlyout(Rectangle flyout, Rectangle owner, Rectangle workArea) => new(
        Math.Clamp(flyout.Left, workArea.Left, Math.Max(workArea.Left, workArea.Right - flyout.Width)),
        Math.Clamp(owner.Bottom - flyout.Height, workArea.Top, Math.Max(workArea.Top, workArea.Bottom - flyout.Height)),
        flyout.Width, flyout.Height);

    public static Rectangle FitInWorkArea(Rectangle window, Rectangle target) => new(
        target.Left + (target.Width - Math.Min(window.Width, target.Width)) / 2,
        target.Top + (target.Height - Math.Min(window.Height, target.Height)) / 2,
        Math.Min(window.Width, target.Width), Math.Min(window.Height, target.Height));

}
