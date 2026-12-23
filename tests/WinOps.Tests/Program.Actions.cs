// Exercises action metadata, declared inputs and manual execution against dedicated test data.
// Run in Windows CI; do not retry a locally quarantined executable or change security settings.
using System.Drawing;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using WinOps;

internal static partial class Program
{
    private static CompiledAction LoadAction(string name)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Actions", name + ".cs");
        return new ActionCompiler().Compile(path, File.ReadAllText(path, Encoding.UTF8));
    }
    private static void ActionChecks(string[] args)
    {
        Check("Recursive copy action copies relative folders and replaces smaller files on disk", () =>
        {
            var root = Path.Combine(Temp, "recursive-copy");
            var source = Path.Combine(root, "source"); var destination = Path.Combine(root, "destination");
            Directory.CreateDirectory(Path.Combine(source, "child")); Directory.CreateDirectory(Path.Combine(source, "empty"));
            Directory.CreateDirectory(destination);
            File.WriteAllText(Path.Combine(source, "child", "new.txt"), "new");
            File.WriteAllText(Path.Combine(source, "small.txt"), "replacement"); File.WriteAllText(Path.Combine(destination, "small.txt"), "x");
            File.WriteAllText(Path.Combine(source, "equal.txt"), "abc"); File.WriteAllText(Path.Combine(destination, "equal.txt"), "xyz");
            File.WriteAllText(Path.Combine(source, "larger.txt"), "x"); File.WriteAllText(Path.Combine(destination, "larger.txt"), "keep this");
            using var action = LoadAction("CopyNewFilesToRight");
            // No host review service means cancellation, never implicit approval.
            action.Execute(new ActionContext(0, _ => { }) { Arguments = [source, destination] });
            Equal(File.ReadAllText(Path.Combine(destination, "small.txt")), "x");
            Equal(Directory.Exists(Path.Combine(destination, "child")), false);
            action.Execute(new ActionContext(0, _ => { }) { Arguments = [source, destination], ReviewCopy = plan => plan.Items.Select(x => x.RelativePath).ToArray() });
            Equal(File.ReadAllText(Path.Combine(destination, "child", "new.txt")), "new");
            Equal(File.ReadAllText(Path.Combine(destination, "small.txt")), "replacement");
            Equal(File.ReadAllText(Path.Combine(destination, "equal.txt")), "xyz");
            Equal(File.ReadAllText(Path.Combine(destination, "larger.txt")), "keep this");
            Equal(Directory.Exists(Path.Combine(destination, "empty")), true);
            Equal(Directory.GetFiles(destination, "*.tmp", SearchOption.AllDirectories).Length, 0);
            Throws(() => action.Execute(new ActionContext(0, _ => { })), "requires Source and Destination");
        });
        Check("Description is required, nonempty, read-only, and documented", () =>
        {
            Throws(() => new ActionCompiler().Compile("Missing.cs", "using WinOps; public class Missing : IWinOpsAction { public void Execute(ActionContext c) {} }"), "Description");
            Throws(() => new ActionCompiler().Compile("Empty.cs", "using WinOps; public class Empty : IWinOpsAction { public string Description => \" \"; public void Execute(ActionContext c) {} }"), "must not be empty");
            Throws(() => new ActionCompiler().Compile("Mutable.cs", "using WinOps; public class Mutable : IWinOpsAction { public string Description {get;set;} = \"mutable\"; public void Execute(ActionContext c) {} }"), "read-only");
            using var action = LoadAction("CopyTimestamp");
            Contains(ActionDocumentation.Render([action.Metadata], []), action.Metadata.Description);
        });
        Check("All enabled shipped actions compile with descriptions", () =>
        {
            foreach (var path in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "Actions"), "*.cs"))
            {
                using var action = new ActionCompiler().Compile(path, File.ReadAllText(path, Encoding.UTF8));
                if (string.IsNullOrWhiteSpace(action.Metadata.Description)) throw new Exception("Missing description.");
            }
        });
        Check("Timestamp action uses the clipboard service", () =>
        {
            using var action = LoadAction("CopyTimestamp"); string? copied = null;
            action.Execute(new ActionContext(0, _ => { }) { CopyText = text => copied = text });
            if (!DateTimeOffset.TryParse(copied, out _)) throw new Exception("Timestamp is not a readable date/time with offset.");
        });
        Check("Folder snapshot and file fingerprint preserve source data", TestReports);
        Check("Input metadata distinguishes folder, file, either, and no input", () =>
        {
            var context = new ActionContext(0, _ => { });
            Equal(ActionInputs.IsSatisfied(ActionInputKind.None, context), true);
            Equal(ActionInputs.IsSatisfied(ActionInputKind.FolderPair, context), false);
            Equal(ActionInputs.IsSatisfied(ActionInputKind.FolderPair, context with { Arguments = ["source", "destination"] }), true);
            Equal(ActionInputs.IsSatisfied(ActionInputKind.File, context), false);
            var folder = ActionInputs.Apply(context, new ActionPathInput(FolderPath: Temp));
            Equal(ActionInputs.IsSatisfied(ActionInputKind.Folder, folder), true);
            Equal(ActionInputs.IsSatisfied(ActionInputKind.File, folder), false);
            Equal(ActionInputs.IsSatisfied(ActionInputKind.FolderOrFile, folder), true);
            var file = ActionInputs.Apply(context, new ActionPathInput(FilePath: "deleted-but-still-watched.txt"));
            Equal(ActionInputs.IsSatisfied(ActionInputKind.File, file), true);
            Equal(ActionInputs.IsSatisfied(ActionInputKind.FolderOrFile, file), true);
        });
        Check("Mismatched watch/action input is rejected before saving", () =>
        {
            var root = Fixture("mismatched-input");
            var source = Source("RequiresFile", "").Replace("public void Execute", "public ActionInputKind Input => ActionInputKind.File; public void Execute");
            File.WriteAllText(Path.Combine(root, "Actions", "RequiresFile.cs"), source, Encoding.UTF8);
            var before = File.ReadAllText(Path.Combine(root, "WinOps.config"), Encoding.UTF8);
            var binding = Configuration.Parse($"WatchFolder:{root}=RequiresFile").Single();
            Throws(() => NewTriggerService.Add(root, binding, null, null), "requires File");
            Equal(File.ReadAllText(Path.Combine(root, "WinOps.config"), Encoding.UTF8), before);
        });
        if (args.Contains("--ui"))
        {
            Check("Copy preview bulk selection, byte totals, font sizing and Explorer buttons", () =>
            {
                var preview = new CopyPreview("source folder", "destination folder", [new("child", true, false), new(Path.Combine("child", "a.txt"), false, true, 12), new("new.txt", false, false, 20)]);
                var opened = new List<string>();
                using var dialog = new CopyPreviewDialog(preview, openFolder: path => opened.Add(path));
                dialog.Show(); Application.DoEvents();
                var list = (CheckedListBox)dialog.Controls.Find("CopyItems", true).Single();
                var totals = dialog.Controls.Find("CopyTotals", true).Single();
                Contains(totals.Text, "2 files checked"); Contains(totals.Text, "32 bytes");
                list.SetItemChecked(0, false); Contains(totals.Text, "1 file checked"); Contains(totals.Text, "20 bytes");
                list.SetItemChecked(1, true); Equal(list.GetItemChecked(0), true); Contains(totals.Text, "32 bytes");
                dialog.Controls.Find("SelectNoneCopy", true).OfType<Button>().Single().PerformClick();
                Contains(totals.Text, "0 files checked"); Contains(totals.Text, "0 bytes"); Equal(dialog.SelectedPaths.Count, 0);
                Equal(dialog.Controls.Find("ProceedCopy", true).Single().Enabled, false);
                dialog.Controls.Find("SelectAllCopy", true).OfType<Button>().Single().PerformClick();
                Equal(dialog.SelectedPaths.Count, 3); Contains(totals.Text, "32 bytes");
                var heading = (TextBox)dialog.Controls.Find("CopyHeading", true).Single(); var before = heading.Height;
                using var font = new Font(heading.Font.FontFamily, heading.Font.Size + 8);
                heading.Font = font; Application.DoEvents();
                if (heading.Height <= before || heading.ClientSize.Height < heading.Font.Height * heading.Lines.Length)
                    throw new Exception("Header did not grow to fit its font and all lines.");
                dialog.Controls.Find("OpenCopySource", true).OfType<Button>().Single().PerformClick();
                dialog.Controls.Find("OpenCopyDestination", true).OfType<Button>().Single().PerformClick();
                Equal(string.Join("|", opened), "source folder|destination folder");
                Equal(dialog.DialogResult, DialogResult.None);
                dialog.Close();
                using var failed = new CopyPreviewDialog(preview, openFolder: _ => throw new IOException("fixture unavailable"));
                failed.Show(); failed.Controls.Find("OpenCopyDestination", true).OfType<Button>().Single().PerformClick();
                Contains(failed.Controls.Find("FolderOpenStatus", true).Single().Text, "fixture unavailable"); failed.Close();
            });
            Check("Copy preview selection, cancellation and timeout fail closed", () =>
            {
                var preview = new CopyPreview("source", "destination", [new("child", true, false), new(Path.Combine("child", "a.txt"), false, false), new("new.txt", false, false)]);
                using (var dialog = new CopyPreviewDialog(preview))
                {
                    dialog.Show(); Application.DoEvents();
                    var list = (CheckedListBox)dialog.Controls.Find("CopyItems", true).Single();
                    list.SetItemChecked(0, false); Equal(list.GetItemChecked(1), false);
                    list.SetItemChecked(1, true); Equal(list.GetItemChecked(0), true);
                    dialog.Controls.Find("ProceedCopy", true).OfType<Button>().Single().PerformClick();
                    Equal(dialog.DialogResult, DialogResult.OK); Equal(dialog.SelectedPaths.Count, 3);
                }
                using (var dialog = new CopyPreviewDialog(preview))
                { dialog.Show(); dialog.Controls.Find("CancelCopy", true).OfType<Button>().Single().PerformClick(); Equal(dialog.DialogResult, DialogResult.Cancel); }
                using (var dialog = new CopyPreviewDialog(preview, TimeSpan.FromMilliseconds(150)))
                { dialog.Show(); PumpUntil(() => !dialog.Visible); Equal(dialog.DialogResult, DialogResult.Cancel); }
            });
            Check("Workspace restores sidebar expansion and Help opens documentation", TestWorkspace);
            Check("Configured sequence copies files only after its final chord", TestConfiguredCopySequence);
            Check("Manual input dialog accepts folder/file paths and remembers the folder", TestInputDialogs);
            Check("Actions submenu prompts for input and executes with that full path", TestManualActionMenu);
        }
        if (args.Contains("--desktop")) Check("New window/mouse/common actions operate on a dedicated window", TestWindowActions);
    }

    private static void TestConfiguredCopySequence()
    {
        var root = Fixture("configured-copy-sequence"); var source = Path.Combine(root, "source"); var destination = Path.Combine(root, "destination");
        Directory.CreateDirectory(Path.Combine(source, "child"));
        File.WriteAllText(Path.Combine(source, "child", "new.txt"), "copied after final chord");
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Actions", "CopyNewFilesToRight.cs"), Path.Combine(root, "Actions", "CopyNewFilesToRight.cs"));
        var binding = Configuration.Parse("Ctrl+Shift+Alt+F19+F20=CopyNewFilesToRight").Single() with { Arguments = [source, destination] };
        File.WriteAllText(Path.Combine(root, "WinOps.config"), binding.ConfigLine);
        using var app = new TrayApplication(root, new LogFile(root));
        try
        {
            var statusPath = Path.Combine(root, "WinOps.status.json");
            PumpUntil(() => File.Exists(statusPath) && JsonDocument.Parse(File.ReadAllText(statusPath)).RootElement.GetProperty("ReloadCount").GetInt32() > 0);
            var window = (HotkeyWindow)typeof(TrayApplication).GetField("_hotkeys", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(app)!;
            SequenceStroke(window, binding.Keys[0]); Equal(Directory.Exists(destination), false);
            // The modal dialog pumps its own UI loop; approve from a UI timer, not after DoEvents returns.
            var reviewedBeforeWrite = false;
            using var approve = new System.Windows.Forms.Timer { Interval = 50 };
            approve.Tick += (_, _) =>
            {
                var preview = Application.OpenForms.OfType<CopyPreviewDialog>().FirstOrDefault();
                if (preview == null) return;
                approve.Stop(); reviewedBeforeWrite = !Directory.Exists(destination);
                preview.Controls.Find("ProceedCopy", true).OfType<Button>().Single().PerformClick();
            };
            approve.Start(); SequenceStroke(window, binding.Keys[1]);
            var copied = Path.Combine(destination, "child", "new.txt"); PumpUntil(() => File.Exists(copied));
            Equal(reviewedBeforeWrite, true);
            Equal(File.ReadAllText(copied), "copied after final chord");
        }
        finally { app.ExitThread(); }
    }

    private static void TestWorkspace()
    {
        var root = Fixture("workspace"); string? opened = null;
        using (var window = new WorkspaceWindow(root, path => opened = path, _ => { }, _ => { }, () => { }, () => { }, _ => { }))
        {
            window.RefreshWorkspace([new("Existing", "Example action", ActionCategory.Common, ActionInputKind.None)], [], true);
            window.Show(); Application.DoEvents();
            window.OpenWorkspace(); Equal(window.NativeVisible, true);
            var options = (Button)window.Controls.Find("OptionsActions", true).Single();
            options.PerformClick(); Application.DoEvents();
            var popup = (ContextMenuStrip)typeof(WorkspaceWindow).GetField("_popupMenu", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!;
            Equal(popup.Visible, true);
            // Dismiss through the message filter, which accesses the menu again after Closed.
            PostMessage(window.Handle, 0x201, 1, (nint)((400 << 16) | 700));
            PostMessage(window.Handle, 0x202, 0, (nint)((400 << 16) | 700)); Application.DoEvents();
            Equal(popup.Visible, false); Equal(popup.IsDisposed, false);
            options.PerformClick(); Application.DoEvents(); Equal(popup.Visible, true);
            popup.Close(); Application.DoEvents(); Equal(popup.IsDisposed, false);
            ((Button)window.Controls.Find("SidebarActions", true).Single()).PerformClick();
            var saved = JsonSerializer.Deserialize<SidebarState>(File.ReadAllText(Path.Combine(root, "WinOps.workspace.json")))!;
            Equal(saved.ActionsExpanded, false); Equal(saved.TemplatesExpanded, true);
            ((Button)window.Controls.Find("SidebarC#", true).Single()).PerformClick();
            ((Button)window.Controls.Find("Help", true).Single()).PerformClick();
            Equal(opened, Path.Combine(root, "README.md"));
            window.Shutdown();
        }
        using var restored = new WorkspaceWindow(root, _ => { }, _ => { }, _ => { }, () => { }, () => { }, _ => { });
        restored.Show(); Application.DoEvents();
        restored.OpenWorkspace(); Equal(restored.NativeVisible, true);
        Contains(((Button)restored.Controls.Find("SidebarTemplates", true).Single()).Text, "▾");
        Contains(((Button)restored.Controls.Find("SidebarActions", true).Single()).Text, "▸");
        Contains(((Button)restored.Controls.Find("SidebarC#", true).Single()).Text, "▸");
        var output = Path.Combine(AppContext.BaseDirectory, "ui"); Directory.CreateDirectory(output);
        using var bitmap = new Bitmap(restored.Width, restored.Height); restored.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));
        bitmap.Save(Path.Combine(output, "Workspace.png")); restored.Shutdown();
    }

    private static void TestReports()
    {
        var root = Path.Combine(Temp, "sample-reports"); var inbox = Path.Combine(root, "Inbox");
        Directory.CreateDirectory(Path.Combine(inbox, "child-folder"));
        var file = Path.Combine(inbox, "sample.txt"); File.WriteAllText(file, "abc", new UTF8Encoding(false));
        var context = new ActionContext(0, _ => { }) { DataDirectory = root, FolderPath = inbox, TriggerKind = TriggerKind.WatchFolder };
        using var folderAction = LoadAction("FolderSnapshot"); folderAction.Execute(context);
        var report = Directory.GetFiles(Path.Combine(root, "Reports"), "FolderSnapshot-*.json").Single();
        using (var document = JsonDocument.Parse(File.ReadAllText(report, Encoding.UTF8)))
        {
            Equal(document.RootElement.GetProperty("FolderPath").GetString(), inbox);
            Equal(document.RootElement.GetProperty("Entries").GetArrayLength(), 2);
        }
        using var fileAction = LoadAction("FileFingerprint");
        var fileContext = context with { FolderPath = null, FilePath = file, TriggerKind = TriggerKind.WatchFile };
        fileAction.Execute(fileContext);
        var fingerprint = Directory.GetFiles(Path.Combine(root, "Reports"), "FileFingerprint-*.json").Single();
        using (var document = JsonDocument.Parse(File.ReadAllText(fingerprint, Encoding.UTF8)))
        {
            Equal(document.RootElement.GetProperty("SHA256").GetString(), "BA7816BF8F01CFEA414140DE5DAE2223B00361A396177A9CB410FF61F20015AD");
            Equal(document.RootElement.GetProperty("SizeBytes").GetInt64(), 3L);
        }
        Equal(File.ReadAllText(file, Encoding.UTF8), "abc");
        File.Delete(file); fileAction.Execute(fileContext);
        using var deleted = JsonDocument.Parse(File.ReadAllText(fingerprint, Encoding.UTF8));
        Equal(deleted.RootElement.GetProperty("Exists").GetBoolean(), false);
    }

    private static void TestInputDialogs()
    {
        var root = Fixture("input-dialog"); var file = Path.Combine(root, "input.txt"); File.WriteAllText(file, "test", Encoding.UTF8);
        var output = Path.Combine(AppContext.BaseDirectory, "ui"); Directory.CreateDirectory(output);
        foreach (var kind in new[] { ActionInputKind.Folder, ActionInputKind.File, ActionInputKind.FolderOrFile })
        {
            var metadata = new ActionMetadata("Example", "Choose the input for this action.", ActionCategory.FileSystem, kind);
            using var dialog = new ActionInputDialog(root, metadata, kind == ActionInputKind.Folder ? root : file);
            dialog.Show(); Application.DoEvents();
            using (var bitmap = new Bitmap(dialog.Width, dialog.Height))
            { dialog.DrawToBitmap(bitmap, new Rectangle(Point.Empty, dialog.Size)); bitmap.Save(Path.Combine(output, "Input-" + kind + ".png")); }
            ((Button)dialog.Controls.Find("RunAction", true).Single()).PerformClick(); Application.DoEvents();
            Equal(dialog.DialogResult, DialogResult.OK);
            if (kind == ActionInputKind.Folder) Equal(dialog.Result!.FolderPath, root); else Equal(dialog.Result!.FilePath, file);
            Equal(new DialogPreferences(root).CurrentDirectory(), root);
            Equal(new DialogPreferences(root).RecentPaths(kind == ActionInputKind.Folder)[0], kind == ActionInputKind.Folder ? root : file);
        }
        using var cancelled = new ActionInputDialog(root, new("Example", "Test", ActionCategory.FileSystem, ActionInputKind.File));
        cancelled.Show(); Application.DoEvents(); cancelled.DialogResult = DialogResult.Cancel; cancelled.Close();
        Equal(cancelled.Result, null);
        var missing = Path.Combine(root, "new-destination", "nested");
        using var destination = new ActionInputDialog(root, new("Destination", "Test", ActionCategory.FileSystem, ActionInputKind.Folder), missing, allowMissingFolder: true);
        destination.Show(); Application.DoEvents();
        ((Button)destination.Controls.Find("RunAction", true).Single()).PerformClick();
        Equal(destination.Result!.FolderPath, missing);
        Equal(Directory.Exists(missing), false); // Acceptance remembers the path without copying/creating it.
        Equal(new DialogPreferences(root).RecentPaths(true)[0], missing);
    }

    private static void TestManualActionMenu()
    {
        var root = Fixture("manual-menu"); var inputFile = Path.Combine(root, "selected.txt"); File.WriteAllText(inputFile, "test", Encoding.UTF8);
        var witness = Path.Combine(root, "witness.txt");
        var source = Source("Existing", $"System.IO.File.WriteAllText(@\"{witness}\", c.FilePath + \"|\" + c.IsManual);")
            .Replace("public void Execute", "public ActionInputKind Input => ActionInputKind.File; public void Execute");
        File.WriteAllText(Path.Combine(root, "Actions", "Existing.cs"), source, Encoding.UTF8);
        File.WriteAllText(Path.Combine(root, "Actions", "AnotherExample.cs"), Source("AnotherExample", ""), Encoding.UTF8);
        File.AppendAllText(Path.Combine(root, "WinOps.config"), "Ctrl+Shift+Alt+F23=AnotherExample\n", Encoding.UTF8);
        var log = new LogFile(root); log.VerifyWritable();
        using var app = new TrayApplication(root, log);
        try
        {
            var status = Path.Combine(root, "WinOps.status.json");
            PumpUntil(() => File.Exists(status));
            var tray = (NotifyIcon)typeof(TrayApplication).GetField("_tray", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(app)!;
            var actions = tray.ContextMenuStrip!.Items.OfType<ToolStripMenuItem>().Single(i => i.Text == "Actions").DropDownItems.OfType<ToolStripMenuItem>().Single(i => i.Text == "Run");
            var item = actions.DropDownItems.OfType<ToolStripMenuItem>().Single(i => (string?)i.Tag == "Existing");
            Equal(item.Tag, "Existing"); Equal(item.ToolTipText, "Test action Existing"); Contains(item.Text!, "…");
            Equal(item.ShortcutKeyDisplayString, "Ctrl+Alt+F24"); Equal(item.ShowShortcutKeys, true); Equal(item.ShortcutKeys, Keys.None);
            var another = actions.DropDownItems.OfType<ToolStripMenuItem>().Single(i => (string?)i.Tag == "AnotherExample");
            Equal(another.ShortcutKeyDisplayString, "Ctrl+Shift+Alt+F23");
            actions.DropDown.Show(new Point(100, 100)); Application.DoEvents();
            using (var bitmap = new Bitmap(actions.DropDown.Width, actions.DropDown.Height))
            {
                actions.DropDown.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));
                var output = Path.Combine(AppContext.BaseDirectory, "ui"); Directory.CreateDirectory(output);
                bitmap.Save(Path.Combine(output, "ActionShortcutColumn.png"));
            }
            actions.DropDown.Hide();
            using var automate = new System.Windows.Forms.Timer { Interval = 100 };
            automate.Tick += (_, _) =>
            {
                var dialog = Application.OpenForms.OfType<ActionInputDialog>().FirstOrDefault(); if (dialog == null) return;
                automate.Stop(); ((PathHistoryComboBox)dialog.Controls.Find("InputPath", true).Single()).Text = inputFile;
                ((Button)dialog.Controls.Find("RunAction", true).Single()).PerformClick();
            };
            automate.Start(); item.PerformClick();
            PumpUntil(() => File.Exists(witness)); Equal(File.ReadAllText(witness, Encoding.UTF8), inputFile + "|True");
            var enabled = tray.ContextMenuStrip.Items.OfType<ToolStripMenuItem>().Single(i => i.Text == "Enabled");
            enabled.PerformClick(); Equal(actions.Enabled, true); Equal(item.Enabled, false);
        }
        finally { app.ExitThread(); }
    }

    private static void TestWindowActions()
    {
        using var form = new Form { Text = "WinOps sample action verification", StartPosition = FormStartPosition.CenterScreen, Size = new Size(500, 300) };
        form.Show(); Application.DoEvents(); var original = Cursor.Position;
        try
        {
            using var pinned = LoadAction("ToggleAlwaysOnTop");
            var context = new ActionContext(form.Handle, _ => { });
            pinned.Execute(context); Equal((ReadWindowStyle(form.Handle, -20) & 8) != 0, true);
            pinned.Execute(context); Equal((ReadWindowStyle(form.Handle, -20) & 8) != 0, false);
            if (File.Exists(Path.Combine(AppContext.BaseDirectory, "Actions", "CenterMouseOnWindow.cs")))
            {
                using var center = LoadAction("CenterMouseOnWindow"); center.Execute(context);
                var visible = Rectangle.Intersect(form.Bounds, Screen.FromHandle(form.Handle).WorkingArea);
                Equal(Cursor.Position, new Point(visible.Left + visible.Width / 2, visible.Top + visible.Height / 2));
            }
            string? copied = null; using var summary = LoadAction("CopyWindowSummary"); summary.Execute(context with { CopyText = text => copied = text });
            Contains(copied!, form.Text); Contains(copied!, "Bounds:"); Contains(copied!, "Mouse:");
        }
        finally { Cursor.Position = original; form.Close(); Application.DoEvents(); }
    }
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] private static extern int ReadWindowStyle(nint window, int index);
}
