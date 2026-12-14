// Uses an accessible helper application with no native menus to distinguish UIA evidence from shortcut guesses.
// Run in Windows CI; do not retry a locally quarantined executable or change security settings.
using System.Diagnostics;
using System.Windows.Automation;
using WinOps;

internal static partial class Program
{
    private static int AutomationHost(string marker)
    {
        var panel = new System.Windows.Controls.StackPanel();
        foreach (var shortcut in new[] { "Ctrl+Alt+Shift+F8", "Ctrl+Alt+Shift+RightClick" })
        {
            var button = new System.Windows.Controls.Button { Content = "Actual accessible command " + shortcut };
            AutomationProperties.SetAcceleratorKey(button, shortcut);
            panel.Children.Add(button);
        }
        var window = new System.Windows.Window { Title = "WinOps UI Automation test", Content = panel, Width = 500, Height = 180, ShowInTaskbar = false };
        window.ContentRendered += (_, _) => File.WriteAllText(marker, "ready");
        return new System.Windows.Application().Run(window);
    }

    private static void AutomationChecks()
    {
        Check("Common shortcut list distinguishes likely use and covers held mouse keys", () =>
        {
            Equal(CommonShortcuts.Find(Hotkey.Parse("Ctrl+C")), "Copy");
            Equal(CommonShortcuts.Find(Hotkey.Parse("Ctrl+Equals")), "Zoom in / application text formatting");
            Equal(CommonShortcuts.Find(Hotkey.Parse("Ctrl+Alt+Shift+F8")), null);
            var root = Fixture("common-list");
            foreach (var text in new[] { "Ctrl+Shift+Tab=Candidate", "HotkeyMouse:Ctrl+Shift+Tab+LeftClick=Candidate" })
            {
                var result = KeyAvailability.Check(root, Configuration.Parse(text).Single());
                Equal(result.Available, false);
                // An actual live app/global conflict can take precedence over the common list.
                if (result.IsLikely) { Contains(result.Message, "Likely"); Contains(result.Details, "not a confirmed binding"); }
            }
        });
        Check("UI Automation finds shortcuts in an app with no native menu for both trigger kinds", () =>
        {
            var root = Fixture("automation-shortcuts");
            var marker = Path.Combine(root, "ready.txt");
            var info = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false };
            info.ArgumentList.Add("--uia-host"); info.ArgumentList.Add(marker);
            using var host = Process.Start(info)!;
            try
            {
                PumpUntil(() => File.Exists(marker));
                var key = Configuration.Parse("Ctrl+Alt+Shift+F8=Candidate").Single();
                Equal(ObservedShortcuts.Find(key.Hotkey), null);
                // Reading availability must never start a desktop scan. Only process startup may do so.
                Equal(AutomationShortcuts.StartCount, 0);
                AutomationShortcuts.Snapshot(key);
                Equal(AutomationShortcuts.StartCount, 0);
                AutomationShortcuts.Start(new AutomationShortcuts.Pacing(0, 10, 1, WindowSeconds: 3));
                PumpUntil(() => AutomationShortcuts.Snapshot(key).Usage != null);
                foreach (var candidate in new[] { key,
                    Configuration.Parse("HotkeyMouse:Ctrl+Alt+Shift+F8+LeftClick=Candidate").Single(),
                    Configuration.Parse("HotkeyMouse:Ctrl+Alt+Shift+RightClick=Candidate").Single() })
                {
                    // The paced traversal publishes each control incrementally, so wait for this specific shortcut.
                    PumpUntil(() => AutomationShortcuts.Snapshot(candidate).Usage != null);
                    var task = KeyAvailability.CheckAsync(root, candidate);
                    PumpUntil(() => task.IsCompleted);
                    var result = task.GetAwaiter().GetResult();
                    Equal(result.Available, false); Contains(result.Message, "UI Automation"); Contains(result.Details, "Actual accessible command");
                }
                var unused = KeyAvailability.CheckAsync(root, Configuration.Parse("Ctrl+Alt+Shift+F11=Candidate").Single());
                PumpUntil(() => unused.IsCompleted);
                Equal(unused.Result.Available, true); Contains(unused.Result.Message, "unverified"); Contains(unused.Result.Details, "UI Automation");
                AutomationShortcuts.Start(); // Reopening dialogs/reloading cannot initiate another pass.
                Equal(AutomationShortcuts.StartCount, 1);
            }
            finally
            {
                host.CloseMainWindow();
                if (!host.WaitForExit(5000)) { host.Kill(); host.WaitForExit(); }
            }
        });
        Check("Accessible shortcut matching supports aliases and refuses unrelated keys and multi-step chords", () =>
        {
            var key = Configuration.Parse("Ctrl+PageUp=Candidate").Single();
            Equal(AutomationShortcuts.Matches("Control+PgUp", key), true);
            Equal(AutomationShortcuts.Matches("Ctrl+K,Ctrl+C", key), false);
            Equal(AutomationShortcuts.Matches("Ctrl+PgDn", key), false);
            var mouse = Configuration.Parse("HotkeyMouse:Alt+Control+LeftClick=Candidate").Single();
            Equal(AutomationShortcuts.Matches("Ctrl+Alt+LeftClick", mouse), true);
            Equal(AutomationShortcuts.Matches("Ctrl+Alt+RightClick", mouse), false);
        });
    }
}
