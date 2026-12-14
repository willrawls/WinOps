// Covers trigger creation, watcher lifecycle and tray dispatch using isolated temporary files.
// Run in Windows CI; do not retry a locally quarantined executable or change security settings.
using System.Collections.Concurrent;
using System.Drawing;
using System.Text;
using System.Reflection;
using System.Runtime.InteropServices;
using WinOps;
using Binding = WinOps.Binding;

internal static partial class Program
{
    private static void ExtendedChecks(string[] args)
    {
        Check("All trigger kinds parse and round-trip", () =>
        {
            var text = "Ctrl+Alt+K=Good\nHotkeyMouse:Ctrl+Shift+K+LeftClick=Good\nWatchFolder:C:\\A=B=Good\nWatchFile:C:\\A=B\\file.txt=Good";
            var parsed = Configuration.Parse(text);
            Equal(parsed[0].Kind, TriggerKind.Hotkey); Equal(parsed[1].Kind, TriggerKind.HotkeyMouse);
            Equal(parsed[2].Path, @"C:\A=B"); Equal(parsed[3].Path, @"C:\A=B\file.txt");
            Equal(string.Join('\n', parsed.Select(b => b.ConfigLine)), text);
            Contains(ActionDocumentation.Render(["Good"], parsed), "C:\\A=B\\file.txt");
            Throws(() => Configuration.Parse("WatchFile:relative.txt=Good"), "absolute");
            Throws(() => Configuration.Parse("HotkeyMouse:Ctrl+Banana=Good"));
        });
        Check("Mouse gesture matching requires exact modifiers and held key", () =>
        {
            var gesture = MouseGesture.Parse("Ctrl+Alt+K+LeftClick");
            Equal(gesture.Matches(3, "LeftClick", key => key == 'K'), true);
            Equal(gesture.Matches(7, "LeftClick", _ => true), false);
            Equal(gesture.Matches(3, "RightClick", _ => true), false);
            Equal(gesture.Matches(3, "LeftClick", _ => false), false);
            Equal(MouseGesture.Parse("Ctrl+Alt+LeftClick").Matches(3, "LeftClick", _ => false), true);
            Throws(() => Configuration.Parse("HotkeyMouse:Ctrl+Alt+LeftClick=Good\nHotkeyMouse:Alt+Control+leftclick=Bad"), "Duplicate");
        });
        Check("Editor preferences honor markdown handler and Notepad++", () =>
        {
            var path = @"C:\some folder\readme.md";
            string? Find(string name) => name == "MarkText.exe" ? @"C:\MarkText.exe" : @"C:\notepad++.exe";
            Equal(FileOpener.Resolve(path, false, Find, _ => true).UseShell, true);
            Equal(FileOpener.Resolve(path, false, Find, _ => false).Program, @"C:\MarkText.exe");
            Equal(FileOpener.Resolve(@"C:\file.cs", false, Find, _ => true).Program, @"C:\notepad++.exe");
            Equal(FileOpener.Resolve(path, false, _ => null, _ => false).Program, "notepad.exe");
            Equal(FileOpener.Resolve(@"C:\folder", true, Find, _ => false).UseShell, true);
        });
        Check("Live key checks detect configured, active, and Windows conflicts without retaining reservations", () =>
        {
            var root = Fixture("availability");
            var mapped = Configuration.Parse("Alt+Control+F24=Candidate").Single();
            var result = KeyAvailability.Check(root, mapped);
            Equal(result.Available, false); Contains(result.Message, "Already mapped to Existing");
            var occupied = Configuration.Parse("Ctrl+Alt+Shift+F9=OtherApp").Single();
            var available = Configuration.Parse("Ctrl+Alt+Shift+F10=Candidate").Single();
            using var owner = new HotkeyWindow(); owner.Apply([occupied]);
            Equal(KeyAvailability.Check(root, occupied).Available, false);
            Contains(KeyAvailability.Check(root, occupied, [occupied]).Message, "Already mapped to OtherApp");
            Equal(KeyAvailability.Check(root, available).Available, true);
            owner.Apply([occupied, available]); // A successful availability probe must immediately release the key.
            File.AppendAllText(Path.Combine(root, "WinOps.config"), "HotkeyMouse:Ctrl+Alt+LeftClick=Existing\n", Encoding.UTF8);
            Equal(KeyAvailability.Check(root, Configuration.Parse("HotkeyMouse:Alt+Control+LeftClick=Candidate").Single()).Available, false);
            var mouse = KeyAvailability.Check(root, Configuration.Parse("HotkeyMouse:Ctrl+Alt+RightClick=Candidate").Single());
            Equal(mouse.Available, true); Contains(mouse.Details, "cannot be verified");
        });
        Check("Stopped gate invalidates queued work across resume", () =>
        {
            var gate = new ExecutionGate(); var before = gate.Epoch;
            Equal(gate.Allows(before), true); gate.SetEnabled(false); Equal(gate.Allows(before), false);
            gate.SetEnabled(true); Equal(gate.Allows(before), false); Equal(gate.Allows(gate.Epoch), true);
            using var action = new ActionCompiler().Compile("Gated.cs", Source("Gated", "throw new System.Exception(\"should not run\");"));
            var errors = new List<string>();
            var runner = new ActionRunner(new LogFile(Temp), errors.Add);
            Equal(runner.RunAsync("Gated", action, new ActionContext(0, _ => { }), () => gate.Allows(before)).GetAwaiter().GetResult(), false);
            Equal(errors.Count, 0);
        });
        Check("Availability follows actual registrations, including the held key of mouse gestures", () =>
        {
            var root = Fixture("actual-shortcuts");
            var candidate = Configuration.Parse("Ctrl+Alt+Shift+F10=Candidate").Single();
            Equal(KeyAvailability.Check(root, candidate).Available, true);
            using (var owner = new HotkeyWindow())
            {
                owner.Apply([candidate]);
                Equal(KeyAvailability.Check(root, candidate).Available, false);
                Equal(KeyAvailability.Check(root, Configuration.Parse("HotkeyMouse:Ctrl+Alt+Shift+F10+LeftClick=Candidate").Single()).Available, false);
            }
            var available = KeyAvailability.Check(root, candidate);
            Equal(available.Available, true); Contains(available.Message, "unverified"); Contains(available.Details, "does not confirm");
            var mouse = KeyAvailability.Check(root, Configuration.Parse("HotkeyMouse:Ctrl+Alt+Shift+F10+LeftClick=Candidate").Single());
            Equal(mouse.Available, true); Contains(mouse.Message, "unverified"); Contains(mouse.Details, "cannot be verified");
        });
        Check("Enabled/stopped state persists", () =>
        {
            new RuntimeState(false).Save(Temp);
            Equal(RuntimeState.Load(Temp, new LogFile(Temp)).Enabled, false);
        });
        Check("Dialog directory is created and a chosen directory persists", () =>
        {
            var root = Path.Combine(Temp, "preferences"); Directory.CreateDirectory(root);
            var initial = Path.Combine(root, "initial");
            var preferences = new DialogPreferences(root, defaultDirectory: initial);
            Equal(preferences.CurrentDirectory(), initial); Equal(Directory.Exists(initial), true);
            var selected = Path.Combine(root, "selected"); Directory.CreateDirectory(selected);
            preferences.RememberDirectory(selected);
            Equal(new DialogPreferences(root, defaultDirectory: initial).CurrentDirectory(), selected);
            Throws(() => preferences.RememberDirectory(Path.Combine(root, "missing")));
            Equal(preferences.CurrentDirectory(), selected);
        });
        Check("Folder and file watchers deliver paths and discard stopped events", TestWatches);
        Check("New Action renames class and constructor and saves atomically", TestNewAction);
        if (args.Contains("--ui"))
        {
            Check("New trigger dialogs render and create each trigger type", TestDialogs);
            Check("Tray toggles, real host dispatch, quiet logging, and double click", TestTray);
        }
        if (args.Contains("--desktop")) Check("Native mouse hook receives a modifier plus mouse click", TestMouseHook);
    }

    private static void TestWatches()
    {
        var root = Path.Combine(Temp, "watches"); Directory.CreateDirectory(root);
        var target = Path.Combine(root, "target.txt"); File.WriteAllText(target, "initial", Encoding.UTF8);
        var folder = Configuration.Parse($"WatchFolder:{root}=Good").Single();
        var file = Configuration.Parse($"WatchFile:{target}=Good").Single();
        var received = new ConcurrentQueue<(Binding Binding, TriggerEvent Event)>();
        var warnings = new ConcurrentQueue<string>();
        var gate = new ExecutionGate();
        using var sources = new TriggerSources([folder, file], Temp, (binding, e) => received.Enqueue((binding, e)), warnings.Enqueue, () => gate.Epoch);
        sources.SetEnabled(true);
        File.WriteAllText(target, "updated", Encoding.UTF8);
        WaitUntil(() => received.Any(e => e.Binding.Kind == TriggerKind.WatchFolder) && received.Any(e => e.Binding.Kind == TriggerKind.WatchFile));
        var events = received.ToArray();
        Equal(events.First(e => e.Binding.Kind == TriggerKind.WatchFile).Binding.Path, target);
        Equal(events.First(e => e.Binding.Kind == TriggerKind.WatchFile).Event.ChangedPath, target);
        if (!events.All(e => e.Event.Epoch == gate.Epoch)) throw new Exception("Watch event did not retain its execution epoch.");
        gate.SetEnabled(false); sources.SetEnabled(false);
        while (received.TryDequeue(out _)) { }
        File.WriteAllText(target, "stopped", Encoding.UTF8); Thread.Sleep(600);
        Equal(received.Count, 0);
        gate.SetEnabled(true); sources.SetEnabled(true); Thread.Sleep(500); Equal(received.Count, 0);
        var replacement = Path.Combine(root, "replacement.tmp"); File.WriteAllText(replacement, "replacement", Encoding.UTF8);
        File.Move(replacement, target, true);
        WaitUntil(() => received.Any(e => e.Binding.Kind == TriggerKind.WatchFile));
        Equal(warnings.Count, 0);
    }

    private static string Fixture(string name)
    {
        var root = Path.Combine(Temp, name);
        Directory.CreateDirectory(Path.Combine(root, "Actions")); Directory.CreateDirectory(Path.Combine(root, "Templates"));
        File.WriteAllText(Path.Combine(root, "Actions", "Existing.cs"), Source("Existing", ""), Encoding.UTF8);
        File.WriteAllText(Path.Combine(root, "WinOps.config"), "# preserve comment\nCtrl+Alt+F24=Existing\n", Encoding.UTF8);
        File.WriteAllText(Path.Combine(root, "Templates", "Example.cs"), "using WinOps; public sealed class Example : IWinOpsAction { public string Description => \"Example action\"; public Example() {} public void Execute(ActionContext c) {} }", Encoding.UTF8);
        foreach (var template in new[] { "WatchFolder.cs", "WatchFile.cs" })
            File.Copy(Path.Combine(AppContext.BaseDirectory, "Templates", template), Path.Combine(root, "Templates", template));
        return root;
    }

    private static void TestNewAction()
    {
        var root = Fixture("creation");
        var binding = Configuration.Parse("Ctrl+Shift+F24=Created").Single();
        var path = NewTriggerService.Add(root, binding, "Created", Path.Combine(root, "Templates", "Example.cs"));
        var source = File.ReadAllText(path!, Encoding.UTF8);
        Contains(source, "class Created"); Contains(source, "public Created()");
        Contains(File.ReadAllText(Path.Combine(root, "WinOps.config"), Encoding.UTF8), "# preserve comment");
        using var valid = PreparedReload.Prepare(root, new Dictionary<string, CompiledAction>());
        Equal(valid.Bindings.Count, 2);
        var before = File.ReadAllText(Path.Combine(root, "WinOps.config"), Encoding.UTF8);
        Throws(() => NewTriggerService.Add(root, Configuration.Parse("Ctrl+Alt+F24=Another").Single(), "Another", Path.Combine(root, "Templates", "Example.cs")), "Duplicate");
        Equal(File.Exists(Path.Combine(root, "Actions", "Another.cs")), false);
        Equal(File.ReadAllText(Path.Combine(root, "WinOps.config"), Encoding.UTF8), before);
        File.WriteAllText(Path.Combine(root, "Templates", "Broken.cs"), "bad source", Encoding.UTF8);
        Throws(() => NewTriggerService.Add(root, Configuration.Parse("Ctrl+Shift+F23=Broken").Single(), "Broken", Path.Combine(root, "Templates", "Broken.cs")));
        Equal(File.Exists(Path.Combine(root, "Actions", "Broken.cs")), false);
        Throws(() => NewTriggerService.Add(root, Configuration.Parse("Ctrl+Shift+F23=Rejected").Single(), "Rejected", Path.Combine(root, "Templates", "Example.cs"), _ => throw new Exception("conflict")), "conflict");
        Equal(File.Exists(Path.Combine(root, "Actions", "Rejected.cs")), false);
    }

    private static void TestDialogs()
    {
        var output = Path.Combine(AppContext.BaseDirectory, "ui"); Directory.CreateDirectory(output);
        foreach (var kind in Enum.GetValues<TriggerKind>())
        {
            var root = Fixture("dialog-" + kind);
            if (kind == TriggerKind.HotkeyMouse)
                File.AppendAllText(Path.Combine(root, "WinOps.config"), "HotkeyMouse:Ctrl+Alt+LeftClick=Existing\n", Encoding.UTF8);
            var target = Path.Combine(root, "watched.txt"); File.WriteAllText(target, "test", Encoding.UTF8);
            using var dialog = new NewTriggerDialog(root, kind, _ => { });
            if (kind is TriggerKind.WatchFolder or TriggerKind.WatchFile)
                Equal(((PathHistoryComboBox)dialog.Controls.Find("WatchPath", true).Single()).Text, kind == TriggerKind.WatchFolder ? @"%USERPROFILE%\Documents" : @"%USERPROFILE%\Path\Filename.xyz");
            dialog.Show(); Application.DoEvents();
            var combo = (ComboBox)dialog.Controls.Find("Action", true).Single(); combo.SelectedIndex = combo.Items.Count - 1;
            ((TextBox)dialog.Controls.Find("NewActionName", true).Single()).Text = "Created";
            ((ComboBox)dialog.Controls.Find("TemplatePath", true).Single()).Text = Path.Combine(root, "Templates", kind switch { TriggerKind.WatchFolder => "WatchFolder.cs", TriggerKind.WatchFile => "WatchFile.cs", _ => "Example.cs" });
            if (kind == TriggerKind.Hotkey)
            {
                var key = (ShortcutKeyboard)dialog.Controls.Find("ShortcutKeyboard", true).Single();
                var status = (Label)dialog.Controls.Find("KeyAvailability", true).Single();
                var create = (Button)dialog.Controls.Find("CreateTrigger", true).Single();
                var altModifier = (CheckBox)dialog.Controls.Find("AltModifier", true).Single();
                using (var occupied = new HotkeyWindow())
                {
                    occupied.Apply(Configuration.Parse("Ctrl+Equals=OtherApplication"));
                    altModifier.Checked = false; key.SelectedKey = "Equals"; Application.DoEvents();
                    Equal(status.BackColor, Color.Pink); Equal(status.ForeColor, Color.White); Equal(create.Enabled, false);
                }
                // Global registration alone does not clear a common shortcut risk.
                altModifier.Checked = true; altModifier.Checked = false;
                Equal(create.Enabled, false); Equal(status.BackColor, Color.Pink);
                altModifier.Checked = true;
                key.SelectedKey = "F24"; Application.DoEvents();
                Contains(status.Text, "Already mapped"); Equal(status.ForeColor, Color.White); Equal(status.BackColor, Color.Pink); Equal(create.Enabled, false);
                using (var conflict = new Bitmap(dialog.Width, dialog.Height))
                {
                    dialog.DrawToBitmap(conflict, new Rectangle(Point.Empty, dialog.Size)); conflict.Save(Path.Combine(output, "HotkeyMapped.png"));
                }
                key.SelectedKey = "F23"; Application.DoEvents();
                PumpUntil(() => !status.Text.StartsWith("Checking"));
                Equal(status.Text, "No conflict found; application usage unverified"); Equal(status.ForeColor, Color.Yellow); Equal(status.BackColor, Color.Blue); Equal(create.Enabled, true);
                var ctrl = (CheckBox)dialog.Controls.Find("CtrlModifier", true).Single();
                var alt = (CheckBox)dialog.Controls.Find("AltModifier", true).Single();
                ctrl.Checked = false; alt.Checked = false;
                Equal(create.Enabled, false); Equal(status.BackColor, Color.Pink);
                ctrl.Checked = true; alt.Checked = true;
                PumpUntil(() => !status.Text.StartsWith("Checking"));
                Equal(status.Text, "No conflict found; application usage unverified"); Equal(create.Enabled, true);
            }
            if (kind == TriggerKind.HotkeyMouse)
            {
                var mouse = (ComboBox)dialog.Controls.Find("MouseButton", true).Single();
                var status = (Label)dialog.Controls.Find("KeyAvailability", true).Single();
                var create = (Button)dialog.Controls.Find("CreateTrigger", true).Single();
                Contains(status.Text, "Already mapped"); Equal(status.BackColor, Color.Pink); Equal(create.Enabled, false);
                mouse.SelectedItem = "RightClick";
                Equal(status.Text, "No WinOps conflict; external mouse use is unverified"); Equal(status.ForeColor, Color.Yellow); Equal(status.BackColor, Color.Blue); Equal(create.Enabled, true);
            }
            if (kind is TriggerKind.WatchFile or TriggerKind.WatchFolder)
            {
                ((PathHistoryComboBox)dialog.Controls.Find("WatchPath", true).Single()).Text = kind == TriggerKind.WatchFile ? target : root;
                PumpUntil(() => ((Button)dialog.Controls.Find("CreateTrigger", true).Single()).Enabled);
                Equal(((NumericUpDown)dialog.Controls.Find("IntervalSeconds", true).Single()).Value, kind == TriggerKind.WatchFile ? 5M : 10M);
                ((NumericUpDown)dialog.Controls.Find("IntervalSeconds", true).Single()).Value = 1;
            }
            Application.DoEvents();
            using var bitmap = new Bitmap(dialog.Width, dialog.Height); dialog.DrawToBitmap(bitmap, dialog.ClientRectangle with { Size = dialog.Size });
            bitmap.Save(Path.Combine(output, kind + ".png"));
            PumpUntil(() => ((Button)dialog.Controls.Find("CreateTrigger", true).Single()).Enabled);
            ((Button)dialog.Controls.Find("CreateTrigger", true).Single()).PerformClick();
            PumpUntil(() => dialog.DialogResult == DialogResult.OK);
            Equal(dialog.DialogResult, DialogResult.OK);
            Equal(File.Exists(Path.Combine(root, "Actions", "Created.cs")), true);
            if (kind is TriggerKind.WatchFile or TriggerKind.WatchFolder)
            {
                var path = Path.Combine(root, "Actions", "Created.cs"); using var compiled = new ActionCompiler().Compile(path, File.ReadAllText(path, Encoding.UTF8));
                Equal(compiled.Metadata.Watch!.Interval, TimeSpan.FromSeconds(1)); Equal(compiled.Metadata.Watch.Path, kind == TriggerKind.WatchFile ? target : root);
            }
            Equal(Configuration.Parse(File.ReadAllText(Path.Combine(root, "WinOps.config"), Encoding.UTF8)).Last().Kind, kind);
            dialog.Close();
        }
    }

    private static void WaitUntil(Func<bool> condition)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (!condition()) { if (watch.Elapsed.TotalSeconds > 8) throw new Exception("Timed out waiting for watch events."); Thread.Sleep(30); }
    }

    private static void PumpUntil(Func<bool> condition)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (!condition())
        {
            Application.DoEvents();
            if (watch.Elapsed.TotalSeconds > 10) throw new Exception("Timed out waiting for the tray host.");
            Thread.Sleep(10);
        }
    }

    private static void TestTray()
    {
        var root = Fixture("tray");
        var marker = Path.Combine(root, "witness.txt");
        File.WriteAllText(Path.Combine(root, "Actions", "Existing.cs"), Source("Existing", $"System.IO.File.AppendAllText(@\"{marker}\", \"run\\n\");"), Encoding.UTF8);
        var log = new LogFile(root); log.VerifyWritable(); log.Startup("test startup");
        using var app = new TrayApplication(root, log);
        var closed = false;
        try
        {
            var statusPath = Path.Combine(root, "WinOps.status.json");
            int Count() => File.Exists(statusPath) ? System.Text.Json.JsonDocument.Parse(File.ReadAllText(statusPath)).RootElement.GetProperty("ReloadCount").GetInt32() : 0;
            PumpUntil(() => Count() > 0);
            var icon = (NotifyIcon)typeof(TrayApplication).GetField("_tray", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(app)!;
            var window = (HotkeyWindow)typeof(TrayApplication).GetField("_hotkeys", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(app)!;
            var menu = icon.ContextMenuStrip!;
            var enabled = menu.Items.OfType<ToolStripMenuItem>().Single(i => i.Text == "Enabled");
            var newMenu = menu.Items.OfType<ToolStripMenuItem>().Single(i => i.Text == "New");
            Equal(string.Join('|', menu.Items.OfType<ToolStripMenuItem>().Select(item => item.Text)), "Exit|Run at sign-in|Restart|Reload Now|Enabled|Run|Edit|New|Template|Open");
            var runMenu = menu.Items.OfType<ToolStripMenuItem>().Single(i => i.Text == "Run");
            Contains(runMenu.DropDownItems[^1].Text!, "trigger(s)"); Equal(runMenu.DropDownItems[^1].Enabled, false);
            var openMenu = menu.Items.OfType<ToolStripMenuItem>().Single(i => i.Text == "Open");
            Equal(string.Join('|', openMenu.DropDownItems.Cast<ToolStripItem>().Select(item => item.Text)), "Configuration|Actions folder|Log|Documentation");
            Equal(menu.Items.OfType<ToolStripMenuItem>().Any(i => i.Text == "Open action documentation"), false);
            Equal(menu.Items.OfType<ToolStripMenuItem>().Single(i => i.Text == "Edit").DropDownItems.Count, 1);
            Equal(menu.Items.OfType<ToolStripMenuItem>().Single(i => i.Text == "Template").DropDownItems.Count, 3);
            Equal(string.Join('|', newMenu.DropDownItems.Cast<ToolStripItem>().Select(i => i.Text)), "Hotkey|Hotkey+Mouse|Watch Folder|Watch File");
            PostMessage(window.Handle, 0x312, 1, 0);
            PumpUntil(() => File.Exists(marker));
            var before = File.ReadAllText(marker);
            Equal(File.ReadAllLines(log.Path).Length, 1); // Startup only; reload/action success is silent.
            enabled.PerformClick(); Equal(enabled.Text, "Stopped"); Equal(enabled.Checked, false);
            using (var probe = new HotkeyWindow()) probe.Apply(Configuration.Parse("Ctrl+Alt+F24=Existing"));
            PostMessage(window.Handle, 0x312, 1, 0);
            for (var i = 0; i < 10; i++) { Application.DoEvents(); Thread.Sleep(10); }
            Equal(File.ReadAllText(marker), before);
            enabled.PerformClick(); Equal(enabled.Text, "Enabled"); Equal(enabled.Checked, true);
            var count = Count();
            var click = typeof(NotifyIcon).GetMethod("OnMouseClick", BindingFlags.NonPublic | BindingFlags.Instance)!;
            var doubleClick = typeof(NotifyIcon).GetMethod("OnMouseDoubleClick", BindingFlags.NonPublic | BindingFlags.Instance)!;
            click.Invoke(icon, [new MouseEventArgs(MouseButtons.Left, 1, 0, 0, 0)]);
            doubleClick.Invoke(icon, [new MouseEventArgs(MouseButtons.Left, 2, 0, 0, 0)]);
            click.Invoke(icon, [new MouseEventArgs(MouseButtons.Left, 1, 0, 0, 0)]);
            PumpUntil(() => Count() > count);
            Equal(File.ReadAllLines(log.Path).Length, 1);
            PostMessage(window.Handle, 0x10, 0, 0);
            PumpUntil(() => File.ReadAllText(log.Path).Contains("[SHUTDOWN]"));
            closed = true;
        }
        finally { if (!closed) app.ExitThread(); }
    }

    private static void TestMouseHook()
    {
        using var form = new Form { Text = "WinOps mouse trigger verification", StartPosition = FormStartPosition.CenterScreen, Size = new Size(500, 240) };
        form.Show(); form.Activate(); Application.DoEvents();
        var original = Cursor.Position;
        var received = false;
        var warnings = new List<string>();
        using var hook = new MouseHook((button, modifiers, _) => { if (button == "MiddleClick" && (modifiers & 3) == 3) received = true; }, warnings.Add);
        var ctrlWasDown = (GetAsyncKeyState(0x11) & 0x8000) != 0;
        var altWasDown = (GetAsyncKeyState(0x12) & 0x8000) != 0;
        try
        {
            Cursor.Position = form.PointToScreen(new Point(100, 100));
            if (!ctrlWasDown) keybd_event(0x11, 0, 0, 0);
            if (!altWasDown) keybd_event(0x12, 0, 0, 0);
            for (var i = 0; i < 5; i++) { Application.DoEvents(); Thread.Sleep(20); }
            mouse_event(0x20, 0, 0, 0, 0); mouse_event(0x40, 0, 0, 0, 0);
            PumpUntil(() => received);
            Equal(warnings.Count, 0);
        }
        finally
        {
            if (!ctrlWasDown) keybd_event(0x11, 0, 2, 0);
            if (!altWasDown) keybd_event(0x12, 0, 2, 0);
            Cursor.Position = original; form.Close(); Application.DoEvents();
        }
    }

    [DllImport("user32.dll")] private static extern bool PostMessage(nint window, uint message, nint wParam, nint lParam);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] private static extern void keybd_event(byte key, byte scan, uint flags, nuint extra);
    [DllImport("user32.dll")] private static extern void mouse_event(uint flags, uint x, uint y, uint data, nuint extra);
}
