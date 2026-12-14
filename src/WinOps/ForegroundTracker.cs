// Remembers the most recently active external application for manual window actions.
// Tray menus and WinOps input dialogs must not replace the intended target window.
using System.Runtime.InteropServices;
using System.Text;

namespace WinOps;

/// <summary>Remember the application window before a tray/menu/dialog takes focus.</summary>
public sealed class ForegroundTracker : IDisposable
{
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 200 };
    private nint _lastWindow;
    public ForegroundTracker() { _timer.Tick += (_, _) => Capture(); Capture(); _timer.Start(); }
    public nint Capture()
    {
        var window = HotkeyWindow.GetForegroundWindow();
        if (IsTarget(window)) _lastWindow = window;
        return IsWindow(_lastWindow) ? _lastWindow : 0;
    }
    private static bool IsTarget(nint window)
    {
        if (window == 0 || !IsWindow(window)) return false;
        GetWindowThreadProcessId(window, out var process);
        if (process == Environment.ProcessId) return false;
        var name = new StringBuilder(256); GetClassName(window, name, name.Capacity);
        return name.ToString() is not ("Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "Progman" or "WorkerW" or "#32768");
    }
    public void Dispose() { _timer.Stop(); _timer.Dispose(); }
    [DllImport("user32.dll")] private static extern bool IsWindow(nint window);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint process);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(nint window, StringBuilder text, int length);
}
