// Windows CI only. All log clearing uses fixture files and clipboard output is injected.
using System.Drawing;
using System.Reflection;
using WinOps;

internal static partial class Program
{
    private static void SharedEditorLogChecks(string[] args)
    {
        Check("Clear Log keeps archives and permits later appends", () =>
        {
            var root = Fixture("clear-log"); var log = new LogFile(root); log.Startup("before");
            File.WriteAllText(log.Path + ".1", "archived"); log.Clear(); Equal(File.ReadAllText(log.Path), "");
            Equal(File.ReadAllText(log.Path + ".1"), "archived"); log.Warning("after"); Contains(File.ReadAllText(log.Path), "after");
        });
        Check("Availability ignores the edited row while retaining other mappings", () =>
        {
            var root = Fixture("edit-availability"); var bindings = Configuration.Parse(File.ReadAllText(Path.Combine(root, "WinOps.config")));
            using var owner = new HotkeyWindow(); owner.Apply(bindings);
            Equal(KeyAvailability.Check(root, bindings.Single(), bindings, owner.OwnedKeys).Available, false);
            Equal(KeyAvailability.Check(root, bindings.Single(), bindings, owner.OwnedKeys, editedLine: bindings.Single().SourceLine).Available, true);
        });
        if (!args.Contains("--ui")) return;
        Check("Log navigation, selection, no-wrap, copy and clear operate on whole entries", TestLogWorkspace);
        Check("Shared New editor creates template source and collects its parameters", TestNewSharedEditor);
        Check("Tray New keyboard and mouse menu items open the shared editor", TestSharedTrayCreation);
        Check("Shared editor shows exactly the selected count of key boxes", () =>
        {
            var root = Fixture("key-boxes");
            foreach (var kind in new[] { TriggerKind.Hotkey, TriggerKind.HotkeyMouse })
            {
                using var editor = new BindingEditorDialog(root, new(0, "", "", "", null, null), [new("Existing", "Test", ActionCategory.Common, ActionInputKind.None)], _ => { }, creating: true, initialKind: kind);
                editor.Show(); Application.DoEvents(); var count = (NumericUpDown)editor.Controls.Find("KeyCount", true).Single();
                foreach (var n in kind == TriggerKind.Hotkey ? new[] { 1, 2, 3 } : new[] { 0, 1 })
                {
                    count.Value = n; Application.DoEvents();
                    for (var i = 1; i <= 3; i++)
                    { Equal(editor.Controls.Find("Key" + i, true).Single().Visible, i <= n); Equal(editor.Controls.Find("KeySeparator" + i, true).Single().Visible, i <= n); }
                }
                editor.Close();
            }
        });
    }

    private static void TestSharedTrayCreation()
    {
        var root = Fixture("shared-tray-create"); var path = Path.Combine(root, "WinOps.config"); var before = File.ReadAllText(path);
        using var app = new TrayApplication(root, new LogFile(root));
        try
        {
            var statusPath = Path.Combine(root, "WinOps.status.json");
            PumpUntil(() => File.Exists(statusPath) && System.Text.Json.JsonDocument.Parse(File.ReadAllText(statusPath)).RootElement.GetProperty("ReloadCount").GetInt32() > 0);
            var tray = (NotifyIcon)typeof(TrayApplication).GetField("_tray", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(app)!;
            var menu = tray.ContextMenuStrip!.Items.OfType<ToolStripMenuItem>().Single(item => item.Text == "Actions").DropDownItems.OfType<ToolStripMenuItem>().Single(item => item.Text == "New");
            foreach (var label in new[] { "Hotkey", "Hotkey+Mouse" })
            {
                var seen = false; Exception? failure = null;
                using var timer = new System.Windows.Forms.Timer { Interval = 50 };
                timer.Tick += (_, _) =>
                {
                    var dialog = Application.OpenForms.Cast<Form>().FirstOrDefault(form => form is BindingEditorDialog or NewTriggerDialog); if (dialog == null) return;
                    timer.Stop();
                    try { Equal(dialog is BindingEditorDialog, true); Equal(dialog.Controls.Find("Key2", true).Single().Visible, false); seen = true; }
                    catch (Exception ex) { failure = ex; }
                    finally { dialog.DialogResult = DialogResult.Cancel; dialog.Close(); }
                };
                timer.Start(); menu.DropDownItems.OfType<ToolStripMenuItem>().Single(item => item.Text == label).PerformClick();
                if (failure != null) throw failure;
                Equal(seen, true); Equal(File.ReadAllText(path), before);
            }
        }
        finally { app.ExitThread(); }
    }

    private static void TestLogWorkspace()
    {
        var root = Fixture("log-workspace"); var log = new LogFile(root);
        var first = "2026-12-22T10:00:00Z [STARTUP] Started\n";
        var last = "2026-12-22T10:01:00Z [ERROR] Failed\nSystem.Exception: example\n   at Example()\n";
        File.WriteAllText(log.Path, first + last); string? copied = null;
        using var window = new WorkspaceWindow(root, _ => { }, _ => { }, _ => { }, () => { }, () => { }, _ => { }, clearLog: log.Clear, copyLogItem: text => copied = text);
        window.OpenWorkspace(); Application.DoEvents();
        var sidebar = (FlowLayoutPanel)typeof(WorkspaceWindow).GetField("_sidebar", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!;
        Equal(string.Join('|', sidebar.Controls.OfType<Button>().Select(button => button.Text)), "Preferences|Log|Configuration|Help");
        ((Button)window.Controls.Find("Log", true).Single()).PerformClick(); Application.DoEvents();
        var table = (DataGridView)window.Controls.Find("LogTable", true).Single(); var details = (TextBox)window.Controls.Find("LogEntryDetails", true).Single();
        Equal(table.Rows.Count, 2); Equal(string.Join('|', table.Columns.Cast<DataGridViewColumn>().Select(column => column.HeaderText)), "Date/Time|Command|Details");
        Equal(table.Rows[0].Cells[0].Value, "Dec 22, 2026 10:00:00 AM"); Equal(table.Rows[0].Cells[0].ToolTipText, "2026-12-22T10:00:00Z");
        Equal(details.WordWrap, false); Contains(details.Text, "System.Exception: example");
        ((Button)window.Controls.Find("CopyLogItem", true).Single()).PerformClick(); Equal(copied, last);
        table.CurrentCell = table.Rows[0].Cells[0]; Application.DoEvents();
        Equal(details.Text, first.Replace("\n", Environment.NewLine));
        ((Button)window.Controls.Find("CopyLogItem", true).Single()).PerformClick(); Equal(copied, first);
        var output = Path.Combine(AppContext.BaseDirectory, "ui"); Directory.CreateDirectory(output);
        using (var bitmap = new Bitmap(window.Width, window.Height)) { window.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size)); bitmap.Save(Path.Combine(output, "Log-Entries.png")); }
        ((Button)window.Controls.Find("ClearLog", true).Single()).PerformClick(); Equal(File.ReadAllText(log.Path), ""); Equal(table.Rows.Count, 0); Equal(details.Text, "");
        Equal(window.Controls.Find("CopyLogItem", true).Single().Enabled, false);
        log.Warning("only entry"); ((Button)window.Controls.Find("RefreshLog", true).Single()).PerformClick(); Contains(details.Text, "only entry");
        window.Shutdown();
    }

    private static void TestNewSharedEditor()
    {
        var root = Fixture("new-shared-editor"); var source = Path.Combine(root, "source"); Directory.CreateDirectory(source);
        BindingEditorDialog? editor = null;
        using (editor = new BindingEditorDialog(root, new(0, "", "", "", null, null), [new("Existing", "Test", ActionCategory.Common, ActionInputKind.None)], binding =>
            NewTriggerService.Add(root, binding, editor!.NewActionName, editor.NewActionTemplate), creating: true))
        {
            editor.Show(); Application.DoEvents(); Exception? failure = null;
            using var automate = new System.Windows.Forms.Timer { Interval = 100 };
            automate.Tick += (_, _) =>
            {
                var dialog = Application.OpenForms.Cast<Form>().FirstOrDefault(form => form.Text == "New action source — WinOps"); if (dialog == null) return;
                automate.Stop();
                try
                {
                    dialog.Controls.Find("NewActionName", true).Single().Text = "CreatedFromShared";
                    dialog.Controls.Find("TemplatePath", true).Single().Text = Path.Combine(AppContext.BaseDirectory, "Templates", "C#", "CopyNewFilesToRight.cs");
                    ((Button)dialog.Controls.Find("PrepareAction", true).Single()).PerformClick();
                    if (dialog.DialogResult != DialogResult.OK) throw new Exception(dialog.Controls.Find("TemplateError", true).Single().Text);
                }
                catch (Exception ex) { failure = ex; dialog.DialogResult = DialogResult.Cancel; dialog.Close(); }
            };
            automate.Start(); ((Button)editor.Controls.Find("CreateActionSource", true).Single()).PerformClick();
            if (failure != null) throw failure;
            Equal(File.Exists(Path.Combine(root, "Actions", "CreatedFromShared.cs")), false);
            editor.Controls.Find("Parameter0", true).Single().Text = source;
            editor.Controls.Find("Parameter1", true).Single().Text = Path.Combine(root, "destination");
            ((NumericUpDown)editor.Controls.Find("KeyCount", true).Single()).Value = 2;
            ((ComboBox)editor.Controls.Find("Key1", true).Single()).SelectedItem = EditorShortcut.Choices.First(key => key.Label == "1");
            ((ComboBox)editor.Controls.Find("Key2", true).Single()).SelectedItem = EditorShortcut.Choices.First(key => key.Label == "R");
            ((Button)editor.Controls.Find("SaveBinding", true).Single()).PerformClick();
            if (editor.Result == null) throw new Exception(editor.Controls.Find("EditorStatus", true).Single().Text);
            Equal(editor.Result.Arguments[0], source); Equal(editor.Result.Keys.Count, 2);
            Contains(File.ReadAllText(Path.Combine(root, "Actions", "CreatedFromShared.cs")), "class CreatedFromShared");
            Equal(Configuration.Parse(File.ReadAllText(Path.Combine(root, "WinOps.config"))).Last().ActionName, "CreatedFromShared");
        }
    }
}
