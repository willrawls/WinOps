// Action source: the public class name must match this filename. The host constructs a fresh instance per invocation and catches ordinary execution exceptions.
// Created from Templates/Mouse.cs. Window movement is this action's only operation.
using System; // Basic CLR types and time values.
using System.Collections.Generic;
using System.ComponentModel; // Win32Exception preserves useful native error information.
using System.Diagnostics;
using System.Drawing;
using System.IO; // Use absolute paths and explicit UTF-8 for persistent files.
using System.Linq;
using System.Runtime.InteropServices; // Declare only the native APIs this action actually uses.
using System.Text; // Encoding.UTF8 and efficient string construction.
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks; // Available for finite helper work; do not make Execute async void.
using System.Windows.Forms; // Desktop geometry/input helpers; Execute itself has no UI message loop.
using WinOps; // The shared action contract and host-provided context services.

public sealed class MoveToOtherMonitor : IWinOpsAction
{
    // Cached for Run Action tooltips and Actions.md; keep this getter side-effect free.
    public string Description => "Move the foreground window to the next monitor, preserving maximized state and fitting its restored size to the destination working area.";
    // Descriptive metadata; it does not limit which APIs the action can call.
    public ActionCategory Category => ActionCategory.Window;
    // Execute runs on the serialized worker. Use context.CopyText for STA clipboard work.
    public void Execute(ActionContext context)
    {
        var window = context.ForegroundWindow;
        if (window == 0 || !IsWindow(window) || window == GetDesktopWindow() || window == GetShellWindow()) return;
        var screens = Screen.AllScreens.OrderBy(s => s.Bounds.Left).ThenBy(s => s.Bounds.Top)
            .ThenBy(s => s.DeviceName, StringComparer.Ordinal).ToArray();
        if (screens.Length < 2) { context.Log("Only one monitor is connected; no move needed."); return; }
        var source = Screen.FromHandle(window);
        var index = Array.FindIndex(screens, s => s.DeviceName == source.DeviceName);
        var target = screens[(index + 1) % screens.Length];
        var placement = new WindowPlacement { Length = Marshal.SizeOf<WindowPlacement>() };
        Check(GetWindowPlacement(window, ref placement), "GetWindowPlacement");
        var maximized = IsZoomed(window);
        Rectangle normal;
        if (maximized)
        {
            normal = placement.Normal.ToRectangle();
            // WINDOWPLACEMENT uses workspace coordinates except for tool windows.
            if ((GetWindowLong(window, -20) & 0x80) == 0)
                normal.Offset(source.WorkingArea.Left - source.Bounds.Left, source.WorkingArea.Top - source.Bounds.Top);
        }
        else
        {
            Check(GetWindowRect(window, out var rect), "GetWindowRect");
            normal = rect.ToRectangle();
        }
        var scale = MonitorDpi(target) / (double)MonitorDpi(source);
        var destination = MapRectangle(normal, source.WorkingArea, target.WorkingArea, scale);
        if (maximized) ShowWindow(window, 9); // Restore before moving; maximize again on the destination.
        try
        {
            Check(SetWindowPos(window, 0, destination.X, destination.Y, destination.Width, destination.Height,
                0x0004 | 0x0010 | 0x0200), "SetWindowPos"); // No z-order, activation, or owner-order change.
        }
        finally { if (maximized && IsWindow(window)) ShowWindow(window, 3); }
        context.Log($"Moved window 0x{window:X} from {source.DeviceName} to {target.DeviceName}.");
    }

    public static Rectangle MapRectangle(Rectangle window, Rectangle source, Rectangle target, double dpiScale)
    {
        // Preserve relative position and physical size across different DPI/work areas, clamping oversized windows.
        var width = Math.Clamp((int)Math.Round(window.Width * dpiScale), 1, target.Width);
        var height = Math.Clamp((int)Math.Round(window.Height * dpiScale), 1, target.Height);
        var xRatio = Math.Clamp((window.Left - source.Left) / (double)Math.Max(1, source.Width - window.Width), 0, 1);
        var yRatio = Math.Clamp((window.Top - source.Top) / (double)Math.Max(1, source.Height - window.Height), 0, 1);
        return new Rectangle(target.Left + (int)Math.Round(xRatio * (target.Width - width)),
            target.Top + (int)Math.Round(yRatio * (target.Height - height)), width, height);
    }

    private static uint MonitorDpi(Screen screen)
    {
        // Use a point inside the monitor so negative-origin and vertically stacked layouts resolve correctly.
        var point = new Point(screen.Bounds.Left + screen.Bounds.Width / 2, screen.Bounds.Top + screen.Bounds.Height / 2);
        var monitor = MonitorFromPoint(point, 2);
        var result = GetDpiForMonitor(monitor, 0, out var x, out _);
        if (result != 0) Marshal.ThrowExceptionForHR(result);
        return x;
    }

    private static void Check(bool success, string operation)
    {
        if (!success) throw new Win32Exception(Marshal.GetLastWin32Error(), $"{operation} failed; the window may have closed or may require elevated permissions.");
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left, Top, Right, Bottom;
        public readonly Rectangle ToRectangle() => Rectangle.FromLTRB(Left, Top, Right, Bottom);
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct WindowPlacement
    {
        public int Length, Flags, ShowCommand;
        public Point MinPosition, MaxPosition;
        public Rect Normal;
    }

    [DllImport("user32.dll")] private static extern bool IsWindow(nint window);
    [DllImport("user32.dll")] private static extern nint GetDesktopWindow();
    [DllImport("user32.dll")] private static extern nint GetShellWindow();
    [DllImport("user32.dll")] private static extern bool IsZoomed(nint window);
    [DllImport("user32.dll")] private static extern bool ShowWindow(nint window, int command);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool GetWindowPlacement(nint window, ref WindowPlacement placement);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool GetWindowRect(nint window, out Rect rect);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] private static extern int GetWindowLong(nint window, int index);
    [DllImport("user32.dll")] private static extern nint MonitorFromPoint(Point point, uint flags);
    [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(nint monitor, int type, out uint x, out uint y);
}
