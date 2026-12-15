// Explicit desktop operations only. No static initializer installs hooks or sends input.
using System.ComponentModel;
using System.Drawing;
using System.Runtime.InteropServices;

namespace WinOps.Extras;

public static class DesktopMouse
{
    public static Rectangle VirtualDesktop => new(Native.GetSystemMetrics(76), Native.GetSystemMetrics(77), Native.GetSystemMetrics(78), Native.GetSystemMetrics(79));
    public static Point Position
    {
        get { if (!Native.GetCursorPos(out var position)) throw new Win32Exception(Marshal.GetLastWin32Error()); return position; }
    }
    public static void MoveTo(Point position)
    {
        var point = ValidatePosition(position);
        Send([Input(point.X, point.Y, 0x8000 | 0x4000 | 0x0001)]);
    }
    public static void Click(Point position, ClickButton button = ClickButton.Left)
    {
        var point = ValidatePosition(position);
        var (down, up, data) = Buttons(button);
        try { Send([Input(point.X, point.Y, 0x8000 | 0x4000 | 1), Input(0, 0, down, data), Input(0, 0, up, data)]); }
        catch
        {
            // A partial SendInput batch could have delivered button-down. Best-effort release prevents
            // leaving that button held if the desktop rejects the remaining events (for example UIPI).
            Native.SendInput(1, [Input(0, 0, up, data)], Marshal.SizeOf<Native.Input>());
            throw;
        }
    }
    internal static Point ValidatePosition(Point position)
    {
        // A virtual-desktop bounding box can contain gaps between physical monitors.
        if (!MouseTiming.IsOnDisplay(position, System.Windows.Forms.Screen.AllScreens.Select(screen => screen.Bounds)))
            throw new ArgumentOutOfRangeException(nameof(position), "Click must be on a connected monitor.");
        return MouseTiming.Normalize(position, VirtualDesktop);
    }
    private static (uint Down, uint Up, uint Data) Buttons(ClickButton button) => button switch
    {
        ClickButton.Left => (2, 4, 0), ClickButton.Right => (8, 16, 0), ClickButton.Middle => (32, 64, 0),
        ClickButton.XButton1 => (128, 256, 1), ClickButton.XButton2 => (128, 256, 2),
        _ => throw new ArgumentOutOfRangeException(nameof(button))
    };
    private static Native.Input Input(int x, int y, uint flags, uint data = 0)
        => new() { Type = 0, Mouse = new() { X = x, Y = y, Flags = flags, Data = data } };
    private static void Send(Native.Input[] inputs)
    {
        if (Native.SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Native.Input>()) != inputs.Length)
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Mouse input was not fully delivered. The target may be elevated or the desktop unavailable.");
    }
}

internal static class Native
{
    [StructLayout(LayoutKind.Sequential)] internal struct MouseInput { public int X, Y; public uint Data, Flags, Time; public nuint ExtraInfo; }
    // MouseInput is the largest INPUT union member on both x86 and x64. Sequential alignment
    // gives the native 28/40-byte INPUT layout without hard-coding a pointer-size-dependent offset.
    [StructLayout(LayoutKind.Sequential)] internal struct Input { public uint Type; public MouseInput Mouse; }
    [DllImport("user32.dll")] internal static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] internal static extern bool GetCursorPos(out Point position);
    [DllImport("user32.dll")] internal static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll", SetLastError = true)] internal static extern uint SendInput(uint count, Input[] inputs, int size);
    internal static bool EscapeDown => (GetAsyncKeyState(0x1B) & 0x8000) != 0;
}
