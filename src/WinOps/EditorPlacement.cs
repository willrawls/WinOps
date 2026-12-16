// Correlates new or reused editor windows with the requested file before moving them.
// A bounded wait avoids moving an unrelated editor when a launch reuses another process.
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace WinOps;

public static class EditorPlacement
{
    public static bool IsEditor(string program) => FileOpenPolicy.IsEditor(program);

    public static IReadOnlyDictionary<nint, string> Windows()
    {
        var windows = new Dictionary<nint, string>();
        EnumWindows((window, _) =>
        {
            if (!IsWindowVisible(window)) return true;
            GetWindowThreadProcessId(window, out var pid);
            try
            {
                using var process = Process.GetProcessById((int)pid);
                if (!IsEditor(process.ProcessName)) return true;
                var title = new StringBuilder(2048); GetWindowText(window, title, title.Capacity);
                windows[window] = title.ToString();
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
            return true;
        }, 0);
        return windows;
    }

    // Wait for a title/handle match, favoring new or foreground windows; retry placement after geometry restoration.
    public static Task FollowOpen(string path, Rectangle target, IReadOnlyDictionary<nint, string> before, Action<string>? warning)
        => FollowOpen(path, target, before, warning, false);

    internal static async Task FollowOpen(string path, Rectangle target, IReadOnlyDictionary<nint, string> before, Action<string>? warning, bool goToEnd)
    {
        try
        {
            var name = Path.GetFileName(path);
            for (var i = 0; i < 80; i++)
            {
                await Task.Delay(100).ConfigureAwait(false);
                var windows = Windows();
                var matches = windows.Where(w => w.Value.Contains(name, StringComparison.OrdinalIgnoreCase)).ToArray();
                var foreground = GetForegroundWindow();
                var chosen = matches.FirstOrDefault(w => !before.ContainsKey(w.Key));
                if (chosen.Key == 0) chosen = matches.FirstOrDefault(w => w.Key == foreground);
                if (chosen.Key == 0) chosen = matches.FirstOrDefault(w => !before.TryGetValue(w.Key, out var title) || title != w.Value);
                // Existing tabs may already show the requested file; only choose an unambiguous match.
                if (chosen.Key == 0 && matches.Length == 1 && i >= 5) chosen = matches[0];
                if (chosen.Key == 0) continue;
                await Task.Delay(250).ConfigureAwait(false);
                Move(chosen.Key, target);
                await Task.Delay(500).ConfigureAwait(false);
                Move(chosen.Key, target); // Some editors restore their saved geometry after showing the window.
                if (goToEnd)
                {
                    // The user may have changed tabs while the editor loaded. Recheck the file title,
                    // then ask Windows for foreground focus before sending any keys.
                    var current = Windows();
                    if (!current.TryGetValue(chosen.Key, out var title) || !title.Contains(name, StringComparison.OrdinalIgnoreCase) ||
                        !EditorNavigation.TryGoToEnd(chosen.Key))
                        warning?.Invoke($"Opened '{path}', but could not send Ctrl+End to its editor window.");
                }
                return;
            }
            warning?.Invoke($"Could not locate the Notepad/Notepad++ window for '{path}' to place it on the mouse monitor.");
        }
        catch (Exception ex) { warning?.Invoke($"Could not place the editor window: {ex.Message}"); }
    }

    // Center the normal rectangle within a working area, including monitors with negative desktop coordinates.
    public static Rectangle Fit(Rectangle window, Rectangle target) => WindowGeometry.FitInWorkArea(window, target);

    // Preserve maximization and clamp normal bounds to the captured monitor working area.
    public static void Move(nint window, Rectangle target)
    {
        if (!GetWindowRect(window, out var current)) return;
        if (target.Contains(current.Rectangle)) return;
        var maximized = IsZoomed(window);
        // A maximized window extends slightly beyond its work area; leave it there on the second pass.
        if (maximized && target.Contains(new Point((current.Left + current.Right) / 2, (current.Top + current.Bottom) / 2))) return;
        if (maximized) ShowWindow(window, 9);
        if (!GetWindowRect(window, out current)) return;
        var next = Fit(current.Rectangle, target);
        if (!SetWindowPos(window, 0, next.X, next.Y, next.Width, next.Height, 0x14))
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        if (maximized) ShowWindow(window, 3);
    }

    [StructLayout(LayoutKind.Sequential)] private struct Rect
    {
        public int Left, Top, Right, Bottom;
        public readonly Rectangle Rectangle => Rectangle.FromLTRB(Left, Top, Right, Bottom);
    }
    private delegate bool WindowCallback(nint window, nint parameter);
    [DllImport("user32.dll")] private static extern bool EnumWindows(WindowCallback callback, nint parameter);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint process);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(nint window, StringBuilder text, int length);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint window, out Rect rectangle);
    [DllImport("user32.dll")] private static extern bool IsZoomed(nint window);
    [DllImport("user32.dll")] private static extern bool ShowWindow(nint window, int command);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
}
