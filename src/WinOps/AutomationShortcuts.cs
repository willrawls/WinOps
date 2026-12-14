using System.Collections.Concurrent;
using System.Diagnostics;
using System.Windows.Automation;

namespace WinOps;

public sealed record AutomationShortcut(string Keys, string Command, string Application);
public sealed record AutomationShortcutResult(string? Usage, string Details);

public static class AutomationShortcuts
{
    private sealed class Scan
    {
        public readonly ConcurrentBag<AutomationShortcut> Entries = [];
        public readonly Stopwatch Age = Stopwatch.StartNew();
        public Task Work = Task.CompletedTask;
        public string Details = "UI Automation coverage is incomplete; private or unexposed shortcuts remain unverified.";
    }
    private static readonly object Gate = new();
    private static Scan? _current;

    public static async Task<AutomationShortcutResult> FindAsync(Binding candidate)
    {
        Scan scan;
        lock (Gate)
        {
            if (_current == null || (_current.Work.IsCompleted && _current.Age.Elapsed > TimeSpan.FromSeconds(4)))
            {
                _current = new Scan();
                var started = _current;
                started.Work = Task.Run(() => Collect(started)); // MTA, never the tray/dialog UI thread.
            }
            scan = _current;
        }
        // A faulty provider may hang. Keep one outstanding worker, and never block the UI or spawn unbounded replacements.
        var finished = await Task.WhenAny(scan.Work, Task.Delay(TimeSpan.FromSeconds(4))).ConfigureAwait(false) == scan.Work;
        var usage = scan.Entries.FirstOrDefault(entry => Matches(entry.Keys, candidate));
        return new(usage == null ? null : $"{usage.Application}: {usage.Command} ({usage.Keys})",
            finished ? scan.Details : "UI Automation timed out; some application shortcuts could not be inspected and remain unverified.");
    }

    public static bool Matches(string text, Binding candidate)
    {
        // Semicolons may separate independent alternatives. Comma-separated multi-step chords are not single hotkeys.
        foreach (var alternative in text.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var normalized = string.Join('+', alternative.Split('+', StringSplitOptions.TrimEntries).Select(token => token.ToUpperInvariant() switch
            {
                "PGUP" => "PageUp", "PGDN" => "PageDown", "DEL" => "Delete", "INS" => "Insert", _ => token
            }));
            try
            {
                var key = Hotkey.Parse(normalized);
                if (candidate.Kind == TriggerKind.Hotkey && candidate.Hotkey == key) return true;
                if (candidate.Kind == TriggerKind.HotkeyMouse && candidate.Mouse is { VirtualKey: > 0 } mouse &&
                    key == new Hotkey(mouse.Modifiers, mouse.VirtualKey)) return true;
            }
            catch (FormatException) { }
            if (candidate.Kind == TriggerKind.HotkeyMouse)
            {
                try { if (MouseGesture.Parse(normalized) == candidate.Mouse) return true; }
                catch (FormatException) { }
            }
        }
        return false;
    }

    private static void Collect(Scan scan)
    {
        try
        {
            var windows = AutomationElement.RootElement.FindAll(TreeScope.Children,
                new NotCondition(new PropertyCondition(AutomationElement.ProcessIdProperty, Environment.ProcessId)));
            var cache = new CacheRequest { TreeScope = TreeScope.Element };
            cache.Add(AutomationElement.NameProperty);
            cache.Add(AutomationElement.AcceleratorKeyProperty);
            var condition = new NotCondition(new PropertyCondition(AutomationElement.AcceleratorKeyProperty, ""));
            for (var i = 0; i < windows.Count; i++)
            {
                if (scan.Age.Elapsed > TimeSpan.FromSeconds(3))
                {
                    scan.Details = "UI Automation scan reached its time limit; remaining application shortcuts are unverified.";
                    break;
                }
                try
                {
                    var window = windows[i];
                    using var process = Process.GetProcessById(window.Current.ProcessId);
                    var app = process.ProcessName;
                    using (cache.Activate())
                    {
                        var elements = window.FindAll(TreeScope.Subtree, condition);
                        for (var j = 0; j < Math.Min(elements.Count, 10000); j++)
                        {
                            if (elements[j].GetCachedPropertyValue(AutomationElement.AcceleratorKeyProperty, true) is not string keys || string.IsNullOrWhiteSpace(keys)) continue;
                            var name = elements[j].GetCachedPropertyValue(AutomationElement.NameProperty, true) as string;
                            scan.Entries.Add(new(keys, string.IsNullOrWhiteSpace(name) ? "Accessible command" : name, app));
                        }
                    }
                }
                catch (Exception ex) when (ex is ElementNotAvailableException or InvalidOperationException or ArgumentException or System.Runtime.InteropServices.COMException or System.ComponentModel.Win32Exception or UnauthorizedAccessException)
                {
                    scan.Details = "Some applications could not be inspected through UI Automation; their shortcuts remain unverified.";
                }
            }
        }
        catch (Exception) { scan.Details = "UI Automation was unavailable; application shortcuts remain unverified."; }
    }
}
