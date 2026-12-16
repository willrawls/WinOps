// Send Ctrl+End only after the requested editor window has been identified and owns foreground focus.
// Native input remains in the Windows adapter, outside the local pure unit test dependency boundary.
using System.Runtime.InteropServices;

namespace WinOps;

internal static class EditorNavigation
{
    public static bool TryGoToEnd(nint window)
    {
        if (window == 0 || !IsWindow(window)) return false;
        // Do not release a key the user is physically holding or turn Ctrl+End into Ctrl+Shift+End.
        foreach (var key in new[] { 0x10, 0x11, 0x12, 0x5B, 0x5C, 0x23 })
            if ((GetAsyncKeyState(key) & 0x8000) != 0) return false;
        if (GetForegroundWindow() != window && !SetForegroundWindow(window)) return false;
        if (GetForegroundWindow() != window) return false;
        Input[] keys = [Key(0x11, 0), Key(0x23, 1), Key(0x23, 3), Key(0x11, 2)];
        if (SendInput((uint)keys.Length, keys, Marshal.SizeOf<Input>()) == keys.Length) return true;
        // Best effort cleanup if Windows accepted only the key-down portion of the batch.
        SendInput(2, [Key(0x23, 3), Key(0x11, 2)], Marshal.SizeOf<Input>());
        return false;
    }
    private static Input Key(ushort key, uint flags) => new() { Type = 1, Data = new() { Keyboard = new() { Key = key, Flags = flags } } };
    [StructLayout(LayoutKind.Sequential)] private struct Keyboard { public ushort Key, Scan; public uint Flags, Time; public nuint Extra; }
    [StructLayout(LayoutKind.Sequential)] private struct Mouse { public int X, Y; public uint Data, Flags, Time; public nuint Extra; }
    [StructLayout(LayoutKind.Explicit)] private struct Payload { [FieldOffset(0)] public Keyboard Keyboard; [FieldOffset(0)] public Mouse Mouse; }
    [StructLayout(LayoutKind.Sequential)] private struct Input { public uint Type; public Payload Data; }
    [DllImport("user32.dll")] private static extern bool IsWindow(nint window);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint window);
    [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint count, Input[] inputs, int size);
}
