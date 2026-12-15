// Verifies archive membership takes priority over unrelated compilation errors.
// Run in Windows CI; do not retry a locally quarantined executable or change security settings.
using System.Reflection;
using System.Text;
using System.Text.Json;
using WinOps;

internal static partial class Program
{
    private static void DisabledChecks(string[] args)
    {
        Check("Disabled files are not compiled and their bindings do not block active keys", () =>
        {
            var root = Fixture("disabled-source");
            var disabled = Path.Combine(root, "Actions", "Disabled", "Nested"); Directory.CreateDirectory(disabled);
            File.WriteAllText(Path.Combine(disabled, "Archived.cs"), "not valid C#", Encoding.UTF8);
            File.WriteAllText(Path.Combine(disabled, "ignored.json"), "not valid json", Encoding.UTF8);
            var config = Path.Combine(root, "WinOps.config");
            File.AppendAllText(config, "Ctrl+Alt+F24=Archived\nBogus=Archived\n", Encoding.UTF8);
            using var prepared = PreparedReload.Prepare(root, new Dictionary<string, CompiledAction>());
            Equal(prepared.Actions.Count, 1); Equal(prepared.Bindings.Count, 1); Equal(prepared.Actions.ContainsKey("Archived"), false);
            var documentation = ActionDocumentation.Render(prepared.Actions.Values.Select(a => a.Metadata), prepared.Bindings);
            if (documentation.Contains("Archived")) throw new Exception("A disabled action appeared in active documentation.");
            File.AppendAllText(config, "Ctrl+Shift+F24=ReallyMissing\n", Encoding.UTF8);
            Throws(() => PreparedReload.Prepare(root, new Dictionary<string, CompiledAction>()), "ReallyMissing");
        });
        Check("An active source takes precedence over its disabled copy", () =>
        {
            var root = Fixture("active-over-archive"); var disabled = Path.Combine(root, "Actions", "Disabled"); Directory.CreateDirectory(disabled);
            File.WriteAllText(Path.Combine(disabled, "Archived.cs"), "invalid archived source", Encoding.UTF8);
            File.WriteAllText(Path.Combine(root, "Actions", "Archived.cs"), Source("Archived", ""), Encoding.UTF8);
            File.AppendAllText(Path.Combine(root, "WinOps.config"), "Ctrl+Shift+F24=Archived\n", Encoding.UTF8);
            using var prepared = PreparedReload.Prepare(root, new Dictionary<string, CompiledAction>());
            Equal(prepared.Actions.ContainsKey("Archived"), true); Equal(prepared.Bindings.Count, 2);
        });
        Check("Disabled bindings are available for reuse while original config lines are preserved", () =>
        {
            var root = Fixture("reuse-disabled-key"); var disabled = Path.Combine(root, "Actions", "Disabled"); Directory.CreateDirectory(disabled);
            File.WriteAllText(Path.Combine(disabled, "Archived.cs"), "invalid archived source", Encoding.UTF8);
            var config = Path.Combine(root, "WinOps.config");
            File.AppendAllText(config, "Ctrl+Alt+Shift+F10=Archived\n", Encoding.UTF8);
            var candidate = Configuration.Parse("Ctrl+Alt+Shift+F10=Existing").Single();
            Equal(KeyAvailability.Check(root, candidate).Available, true);
            NewTriggerService.Add(root, candidate, null, null);
            Contains(File.ReadAllText(config, Encoding.UTF8), "Ctrl+Alt+Shift+F10=Archived");
            using var prepared = PreparedReload.Prepare(root, new Dictionary<string, CompiledAction>());
            Equal(prepared.Bindings.Count, 2);
            File.WriteAllText(Path.Combine(root, "Actions", "Archived.cs"), Source("Archived", ""), Encoding.UTF8);
            Throws(() => PreparedReload.Prepare(root, new Dictionary<string, CompiledAction>()), "Duplicate");
        });
        if (args.Contains("--ui"))
        {
            Check("Moving an action to Disabled releases its key and removes its menu entry; restore reenables it", TestDisabledReload);
            Check("Another source's compilation failure cannot keep a disabled action active", TestDisabledDuringFailure);
        }
    }

    private static void TestDisabledReload()
    {
        var root = Fixture("live-disable"); var active = Path.Combine(root, "Actions", "Existing.cs");
        var disabled = Path.Combine(root, "Actions", "Disabled"); Directory.CreateDirectory(disabled);
        var archived = Path.Combine(disabled, "Existing.cs"); var source = File.ReadAllText(active, Encoding.UTF8);
        var log = new LogFile(root); log.VerifyWritable(); using var app = new TrayApplication(root, log);
        try
        {
            var statusPath = Path.Combine(root, "WinOps.status.json");
            int Count() => File.Exists(statusPath) ? JsonDocument.Parse(File.ReadAllText(statusPath)).RootElement.GetProperty("ReloadCount").GetInt32() : 0;
            PumpUntil(() => Count() > 0);
            var tray = (NotifyIcon)typeof(TrayApplication).GetField("_tray", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(app)!;
            var menu = tray.ContextMenuStrip!.Items.OfType<ToolStripMenuItem>().Single(i => i.Text == "Actions").DropDownItems.OfType<ToolStripMenuItem>().Single(i => i.Text == "Run");
            Equal(menu.DropDownItems.OfType<ToolStripMenuItem>().Any(i => (string?)i.Tag == "Existing"), true);
            var before = Count(); File.Move(active, archived);
            PumpUntil(() => Count() > before);
            Equal(menu.DropDownItems.OfType<ToolStripMenuItem>().Any(i => (string?)i.Tag == "Existing"), false);
            using (var probe = new HotkeyWindow()) probe.Apply(Configuration.Parse("Ctrl+Alt+F24=Probe"));
            before = Count(); File.WriteAllText(archived, "broken code must be ignored", Encoding.UTF8);
            var wait = System.Diagnostics.Stopwatch.StartNew();
            while (wait.ElapsedMilliseconds < 1000) { Application.DoEvents(); Thread.Sleep(10); }
            Equal(Count(), before); Equal(new FileInfo(log.Path).Length, 0L);
            File.WriteAllText(archived, source, Encoding.UTF8); File.Move(archived, active);
            PumpUntil(() => Count() > before);
            Equal(menu.DropDownItems.OfType<ToolStripMenuItem>().Any(i => (string?)i.Tag == "Existing"), true);
            using var owner = new HotkeyWindow(); Throws(() => owner.Apply(Configuration.Parse("Ctrl+Alt+F24=Probe")), "Cannot register");
        }
        finally { app.ExitThread(); }
    }

    private static void TestDisabledDuringFailure()
    {
        var root = Fixture("disable-despite-failure"); var actions = Path.Combine(root, "Actions");
        var disabled = Path.Combine(actions, "Disabled"); Directory.CreateDirectory(disabled);
        var other = Path.Combine(actions, "Other.cs"); File.WriteAllText(other, Source("Other", ""), Encoding.UTF8);
        var log = new LogFile(root); log.VerifyWritable(); using var app = new TrayApplication(root, log);
        try
        {
            var statusPath = Path.Combine(root, "WinOps.status.json");
            PumpUntil(() => File.Exists(statusPath));
            File.WriteAllText(other, "broken active source", Encoding.UTF8);
            File.Move(Path.Combine(actions, "Existing.cs"), Path.Combine(disabled, "Existing.cs"));
            bool Failed()
            {
                using var status = JsonDocument.Parse(File.ReadAllText(statusPath));
                return status.RootElement.GetProperty("LastError").ValueKind == JsonValueKind.String;
            }
            PumpUntil(Failed);
            var tray = (NotifyIcon)typeof(TrayApplication).GetField("_tray", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(app)!;
            var menu = tray.ContextMenuStrip!.Items.OfType<ToolStripMenuItem>().Single(i => i.Text == "Actions").DropDownItems.OfType<ToolStripMenuItem>().Single(i => i.Text == "Run");
            Equal(menu.DropDownItems.OfType<ToolStripMenuItem>().Any(i => (string?)i.Tag == "Existing"), false);
            Equal(menu.DropDownItems.OfType<ToolStripMenuItem>().Any(i => (string?)i.Tag == "Other"), true);
            using var probe = new HotkeyWindow(); probe.Apply(Configuration.Parse("Ctrl+Alt+F24=Probe"));
            if (File.ReadAllText(Path.Combine(root, "Actions.md"), Encoding.UTF8).Contains("## Existing")) throw new Exception("Disabled action remained in documentation.");
        }
        finally { app.ExitThread(); }
    }
}
