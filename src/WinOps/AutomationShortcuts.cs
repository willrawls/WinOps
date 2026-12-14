using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows.Automation;

[assembly: InternalsVisibleTo("WinOps.Tests")]
namespace WinOps;

/// <summary>Only command names and declared accelerator text are retained, never typed input.</summary>
public sealed record AutomationShortcut(string Keys, string Command, string Application);
public sealed record AutomationShortcutResult(string? Usage, string Details);

/// <summary>One paced, read-only UI Automation pass per process. Queries only read the accumulated snapshot.</summary>
public static class AutomationShortcuts
{
    private static readonly object Gate = new();
    private static readonly ConcurrentBag<AutomationShortcut> Entries = [];
    private static Task? _work;
    private static string _status = "Startup shortcut scan has not started; application usage is unverified.";
    private static long _lastProgress;
    internal static int StartCount { get; private set; }
    public static bool Completed => _work?.IsCompleted == true;
    public static int EntryCount => Entries.Count;

    // Production pauses allow startup to settle and space out every remote navigation call.
    // Tests shorten the delays while using the same one-shot scheduling and traversal.
    internal sealed record Pacing(int StartupMs = 10000, int WindowMs = 750, int ControlMs = 75, int PerWindowLimit = 1000, int WindowSeconds = 120);
    public static void Start() => Start(new Pacing());
    internal static void Start(Pacing pacing)
    {
        lock (Gate)
        {
            if (_work != null) return; // Reloads and additional callers cannot restart the scan, even after failure.
            StartCount++;
            Volatile.Write(ref _status, "Startup shortcut scan scheduled; application usage is unverified.");
            Interlocked.Exchange(ref _lastProgress, Environment.TickCount64);
            _work = Task.Run(() => Collect(pacing)); // MTA worker, never the tray/dialog UI thread.
        }
    }

    public static string Status => _work is { IsCompleted: false } && Environment.TickCount64 - Interlocked.Read(ref _lastProgress) > 150000
        ? "Startup scan is waiting on a slow provider; shortcut coverage remains incomplete and unverified."
        : Volatile.Read(ref _status);

    /// <summary>Immediate lookup: never interrogates another process or waits for the startup scan.</summary>
    public static AutomationShortcutResult Snapshot(Binding candidate)
    {
        var usage = Entries.FirstOrDefault(entry => Matches(entry.Keys, candidate));
        return new(usage == null ? null : $"{usage.Application}: {usage.Command} ({usage.Keys})", "UI Automation: " + Status);
    }
    // Preserve the existing caller shape, but remove all scan initiation from availability queries.
    public static Task<AutomationShortcutResult> FindAsync(Binding candidate) => Task.FromResult(Snapshot(candidate));

    public static bool Matches(string text, Binding candidate)
    {
        // Semicolons separate alternatives; comma-separated multi-step chords are not single hotkeys.
        foreach (var alternative in text.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var normalized = string.Join('+', alternative.Split('+', StringSplitOptions.TrimEntries).Select(token => token.ToUpperInvariant() switch
            { "PGUP" => "PageUp", "PGDN" => "PageDown", "DEL" => "Delete", "INS" => "Insert", _ => token }));
            try
            {
                var key = Hotkey.Parse(normalized);
                if (candidate.Kind == TriggerKind.Hotkey && candidate.Hotkey == key) return true;
                if (candidate.Kind == TriggerKind.HotkeyMouse && candidate.Mouse is { VirtualKey: > 0 } mouse && key == new Hotkey(mouse.Modifiers, mouse.VirtualKey)) return true;
            }
            catch (FormatException) { /* Unrecognized/localized labels cannot establish availability. */ }
            if (candidate.Kind == TriggerKind.HotkeyMouse)
            {
                try { if (MouseGesture.Parse(normalized) == candidate.Mouse) return true; }
                catch (FormatException) { }
            }
        }
        return false;
    }

    private static async Task Collect(Pacing pacing)
    {
        try
        {
            await Pause(pacing.StartupMs).ConfigureAwait(false);
            // Capture visible top-level handles once; later applications remain unverified until the next launch.
            var windows = new List<(nint Handle, uint Process)>();
            EnumWindows((handle, _) => { GetWindowThreadProcessId(handle, out var pid); if (pid != Environment.ProcessId && IsWindowVisible(handle)) windows.Add((handle, pid)); return true; }, 0);
            var cache = new CacheRequest { TreeScope = TreeScope.Element };
            cache.Add(AutomationElement.NameProperty); cache.Add(AutomationElement.AcceleratorKeyProperty);
            var walker = TreeWalker.ControlViewWalker;
            var incomplete = false;
            for (var i = 0; i < windows.Count; i++)
            {
                await Pause(pacing.WindowMs).ConfigureAwait(false);
                Volatile.Write(ref _status, $"Startup shortcut scan: window {i + 1}/{windows.Count}; unexposed shortcuts remain unverified.");
                try
                {
                    using var process = Process.GetProcessById((int)windows[i].Process);
                    var application = process.ProcessName;
                    var remaining = pacing.PerWindowLimit;
                    var elapsed = Stopwatch.StartNew();
                    await Pause(pacing.ControlMs).ConfigureAwait(false);
                    var root = AutomationElement.FromHandle(windows[i].Handle);
                    await Pause(pacing.ControlMs).ConfigureAwait(false);
                    root = root.GetUpdatedCache(cache);
                    await Visit(root, 0).ConfigureAwait(false);

                    async Task Visit(AutomationElement element, int depth)
                    {
                        if (depth > 40 || remaining-- <= 0 || elapsed.Elapsed.TotalSeconds > pacing.WindowSeconds) { incomplete = true; return; }
                        if (element.GetCachedPropertyValue(AutomationElement.AcceleratorKeyProperty, true) is string keys && !string.IsNullOrWhiteSpace(keys))
                        {
                            var name = element.GetCachedPropertyValue(AutomationElement.NameProperty, true) as string;
                            Entries.Add(new(keys, string.IsNullOrWhiteSpace(name) ? "Accessible command" : name, application));
                        }
                        // Both child and sibling navigation contact providers, so each gets its own pause.
                        await Pause(pacing.ControlMs).ConfigureAwait(false);
                        var child = walker.GetFirstChild(element, cache);
                        while (child != null && remaining > 0 && elapsed.Elapsed.TotalSeconds <= pacing.WindowSeconds)
                        {
                            await Visit(child, depth + 1).ConfigureAwait(false);
                            await Pause(pacing.ControlMs).ConfigureAwait(false);
                            child = walker.GetNextSibling(child, cache);
                        }
                        if (child != null) incomplete = true;
                    }
                }
                catch (Exception ex) when (ex is ElementNotAvailableException or InvalidOperationException or ArgumentException or COMException or System.ComponentModel.Win32Exception or UnauthorizedAccessException)
                { incomplete = true; } // A closed/inaccessible window must not abort the remaining windows.
            }
            Volatile.Write(ref _status, incomplete
                ? "Startup shortcut scan finished with incomplete coverage; undiscovered shortcuts remain unverified. No scan repeats this launch."
                : "Startup shortcut scan finished; private shortcuts and apps opened later remain unverified. No scan repeats this launch.");
        }
        catch (Exception) { Volatile.Write(ref _status, "Startup shortcut scan unavailable; application usage remains unverified. No automatic retry this launch."); }
    }

    private static async Task Pause(int milliseconds)
    {
        Interlocked.Exchange(ref _lastProgress, Environment.TickCount64);
        await Task.Delay(milliseconds).ConfigureAwait(false);
    }
    private delegate bool WindowCallback(nint window, nint parameter);
    [DllImport("user32.dll")] private static extern bool EnumWindows(WindowCallback callback, nint parameter);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint process);
}
