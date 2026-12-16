// Windows UI/input and dynamic-action scenarios run only in GitHub Windows CI.
using System.Reflection;
using System.Text;
using WinOps;

internal static partial class Program
{
    private static void ErrorIntegrationChecks(string[] args)
    {
        Check("Unbound references are validated without registering keys or watches", () =>
        {
            var root = Fixture("unbound");
            File.WriteAllText(Path.Combine(root, "WinOps.config"), "=Existing", Encoding.UTF8);
            using var prepared = PreparedReload.Prepare(root, new Dictionary<string, CompiledAction>());
            Equal(prepared.Bindings.Single().Kind, TriggerKind.Unbound);
            using var keys = new HotkeyWindow(); keys.Apply(prepared.Bindings); Equal(keys.Count, 0);
            using var sources = new TriggerSources(prepared.Bindings, root, (_, _) => throw new Exception("Manual entry dispatched"), _ => { }, () => 0);
            sources.SetEnabled(true);
            File.WriteAllText(Path.Combine(root, "WinOps.config"), "=MissingAction", Encoding.UTF8);
            var missing = Throws(() => PreparedReload.Prepare(root, new Dictionary<string, CompiledAction>()), "MissingAction");
            Contains(missing.Message, "unbound declaration"); Contains(missing.Message, "WinOps.config(1)");
        });
        Check("Action loading errors name the file/action and unwrap constructor failures", () =>
        {
            var root = Fixture("action-load-errors");
            File.WriteAllText(Path.Combine(root, "Actions", "BrokenMetadata.cs"), "using WinOps; public sealed class BrokenMetadata : IWinOpsAction { public BrokenMetadata() { throw new System.InvalidOperationException(\"metadata boom\"); } public string Description => \"Example\"; public void Execute(ActionContext c) {} }", Encoding.UTF8);
            File.WriteAllText(Path.Combine(root, "WinOps.config"), "=BrokenMetadata", Encoding.UTF8);
            var error = Throws(() => PreparedReload.Prepare(root, new Dictionary<string, CompiledAction>()));
            Contains(error.Message, "Loading action 'BrokenMetadata'"); Contains(error.Message, "BrokenMetadata.cs"); Contains(error.Message, "metadata boom");
        });
        Check("Watch validation and key reservation errors identify their action", () =>
        {
            var root = Fixture("watch-owner");
            File.WriteAllText(Path.Combine(root, "WinOps.config"), $"WatchFile:{Path.Combine(root, "absent.txt")}=Existing", Encoding.UTF8);
            Contains(Throws(() => PreparedReload.Prepare(root, new Dictionary<string, CompiledAction>())).Message, "action 'Existing'");
            using var owner = new HotkeyWindow(); using var other = new HotkeyWindow();
            var key = Configuration.Parse("Ctrl+Alt+Shift+F22=ErrorOwner"); owner.Apply(key);
            Contains(Throws(() => other.Apply(key)).Message, "ErrorOwner");
        });
        Check("Explicit action errors notify with action context and log the full message", () =>
        {
            var root = Path.Combine(Temp, "explicit-action-error"); Directory.CreateDirectory(root);
            var notifications = new List<string>(); var log = new LogFile(root);
            using var action = new ActionCompiler().Compile("ReportsError.cs", Source("ReportsError", "c.Error(\"Specific action failure\");"));
            new ActionRunner(log, notifications.Add).RunAsync("ReportsError", action, 0).GetAwaiter().GetResult();
            Contains(notifications.Single(), "ReportsError"); Contains(notifications.Single(), "Specific action failure");
            Contains(File.ReadAllText(log.Path), "ReportsError");
        });
        if (args.Contains("--ui")) Check("Manual entry runs from tray and error-balloon click opens the log route", () =>
        {
            var root = Fixture("balloon-log"); var witness = Path.Combine(root, "manual-ran.txt");
            File.WriteAllText(Path.Combine(root, "WinOps.config"), "=Existing", Encoding.UTF8);
            File.WriteAllText(Path.Combine(root, "Actions", "Existing.cs"), Source("Existing", $"System.IO.File.WriteAllText(@\"{witness}\", \"ran\");"), Encoding.UTF8);
            var opened = new List<string>(); var log = new LogFile(root);
            using var app = new TrayApplication(root, log, opened.Add);
            try
            {
                var icon = (NotifyIcon)typeof(TrayApplication).GetField("_tray", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(app)!;
                PumpUntil(() => File.Exists(Path.Combine(root, "Actions.md")));
                var keys = (HotkeyWindow)typeof(TrayApplication).GetField("_hotkeys", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(app)!;
                Equal(keys.Count, 0);
                var operations = icon.ContextMenuStrip!.Items.OfType<ToolStripMenuItem>().Single(i => i.Text == "Actions");
                var run = operations.DropDownItems.OfType<ToolStripMenuItem>().Single(i => i.Text == "Run");
                run.DropDownItems.OfType<ToolStripMenuItem>().Single(i => i.Tag as string == "Existing").PerformClick();
                PumpUntil(() => File.Exists(witness));
                var notify = typeof(TrayApplication).GetMethod("NotifyError", BindingFlags.Instance | BindingFlags.NonPublic)!;
                var click = typeof(NotifyIcon).GetMethod("OnBalloonTipClicked", BindingFlags.Instance | BindingFlags.NonPublic)!;
                notify.Invoke(app, ["Action 'Existing' failed: example error. Click to open the log."]);
                click.Invoke(icon, [EventArgs.Empty]); Equal(opened.Single(), log.Path);
                click.Invoke(icon, [EventArgs.Empty]); Equal(opened.Count, 1);
                notify.Invoke(app, ["second failure"]);
                typeof(TrayApplication).GetMethod("NotifyInformation", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(app, ["Existing", "Information"]);
                click.Invoke(icon, [EventArgs.Empty]); Equal(opened.Count, 1);
            }
            finally { app.ExitThread(); }
        });
        if (args.Contains("--extras-desktop")) Check("Ctrl+End is delivered to the verified foreground editor after startup", () =>
        {
            using var form = new Form { Text = "WinOps CI log editor", Width = 500, Height = 300 };
            using var text = new TextBox { Multiline = true, Dock = DockStyle.Fill, Text = string.Join(Environment.NewLine, Enumerable.Range(0, 80).Select(i => "Log line " + i)) };
            form.Controls.Add(text); form.Show(); form.Activate(); text.Focus(); text.SelectionStart = 0; Application.DoEvents();
            try
            {
                Equal(EditorNavigation.TryGoToEnd(0), false);
                Equal(EditorNavigation.TryGoToEnd(form.Handle), true);
                PumpUntil(() => text.SelectionStart == text.TextLength);
            }
            finally { form.Close(); Application.DoEvents(); }
        });
    }
}
