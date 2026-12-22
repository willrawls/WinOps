// Real dialogs, file replacement and dynamic action metadata run in Windows CI only.
using System.Drawing;
using System.Reflection;
using WinOps;

internal static partial class Program
{
    private static void ConfigurationEditorIntegrationChecks(string[] args)
    {
        Check("Config editor validates parameters and preserves the file on failures", () =>
        {
            var root = Fixture("configuration-save"); var source = Path.Combine(root, "source"); var destination = Path.Combine(root, "destination");
            Directory.CreateDirectory(source);
            File.Copy(Path.Combine(AppContext.BaseDirectory, "Actions", "CopyNewFilesToRight.cs"), Path.Combine(root, "Actions", "CopyNewFilesToRight.cs"));
            var path = Path.Combine(root, "WinOps.config");
            var binding = BEditor("Ctrl+Shift+Alt+1+R", source, destination);
            var snapshot = "# keep this comment\nCtrl+Alt+F24=Existing\n" + binding.ConfigLine + "\n";
            File.WriteAllText(path, snapshot);
            using var current = PreparedReload.Prepare(root, new Dictionary<string, CompiledAction>());
            Equal(current.Actions["CopyNewFilesToRight"].Metadata.Parameters[0].Name, "Source");
            Equal(current.Actions["CopyNewFilesToRight"].Metadata.Parameters[1].Name, "Destination");
            var row = ConfigurationDocument.Rows(snapshot).Last();
            ConfigurationEditor.Save(root, snapshot, row, BEditor("Ctrl+Shift+Alt+1+1", source, destination), current.Actions, _ => { });
            var saved = File.ReadAllText(path); Contains(saved, "# keep this comment\nCtrl+Alt+F24=Existing\n");
            Equal(Configuration.Parse(saved).Last().Keys[1], Configuration.Parse(saved).Last().Keys[0]);
            Equal(Configuration.Parse(saved).Last().Arguments[0], source);
            Throws(() => ConfigurationEditor.Save(root, snapshot, row, binding, current.Actions, _ => { }), "changed");
            row = ConfigurationDocument.Rows(saved).Last();
            Throws(() => ConfigurationEditor.Save(root, saved, row, binding, current.Actions, _ => throw new InvalidOperationException("blocked registration")), "blocked registration");
            Equal(File.ReadAllText(path), saved);
            Throws(() => ConfigurationEditor.Save(root, saved, row, BEditor("Ctrl+Alt+Q", Path.Combine(root, "missing"), destination), current.Actions, _ => { }), "does not exist");
            Equal(File.ReadAllText(path), saved);
            Throws(() => ConfigurationEditor.Save(root, saved, row, BEditor("Ctrl+Alt+F24+R", source, destination), current.Actions, _ => { }), "Ambiguous");
            Equal(File.ReadAllText(path), saved);
        });
        if (args.Contains("--ui")) Check("Dark Owl configuration table opens a multi-key parameter editor on double click", TestConfigurationTableEditor);
    }

    private static WinOps.Binding BEditor(string keys, string source, string destination)
        => Configuration.Parse(keys + "=" + new ActionCall("CopyNewFilesToRight", [source, destination]).Text).Single();

    private static void TestConfigurationTableEditor()
    {
        var root = Fixture("configuration-table"); var path = Path.Combine(root, "WinOps.config");
        var original = "# retained\n" + BEditor("Ctrl+Shift+Alt+1+R", Path.Combine(root, "source"), Path.Combine(root, "destination")).ConfigLine + "\n=Existing\n";
        File.WriteAllText(path, original);
        using var compiled = LoadAction("CopyNewFilesToRight"); WinOps.Binding? saved = null;
        using var workspace = new WorkspaceWindow(root, _ => { }, _ => { }, _ => { }, () => { }, () => { }, _ => { }, (snapshot, row, replacement) =>
        { saved = replacement; File.WriteAllText(path, ConfigurationDocument.Replace(snapshot, row, replacement)); });
        workspace.RefreshWorkspace([compiled.Metadata, new("Existing", "Example", ActionCategory.Common, ActionInputKind.None)], [], true);
        workspace.OpenWorkspace(); Application.DoEvents();
        ((Button)workspace.Controls.Find("Configuration", true).Single()).PerformClick(); Application.DoEvents();
        var table = (DataGridView)workspace.Controls.Find("ConfigurationTable", true).Single();
        Equal(table.Columns.Count, 2); Equal(table.Columns[0].HeaderText, "Trigger"); Equal(table.Columns[1].HeaderText, "Action"); Equal(table.Rows.Count, 2);
        Equal(workspace.BackColor, DarkOwlTheme.Background); Equal(table.BackgroundColor, DarkOwlTheme.Background);
        Equal(table.Rows[0].Cells[0].Value, "Ctrl+Shift+Alt+1+R");
        using var automate = new System.Windows.Forms.Timer { Interval = 100 };
        Exception? editorFailure = null;
        automate.Tick += (_, _) =>
        {
            var dialog = Application.OpenForms.OfType<BindingEditorDialog>().FirstOrDefault(); if (dialog == null) return;
            automate.Stop();
            try
            {
            Equal(dialog.BackColor, DarkOwlTheme.Background);
            var count = (NumericUpDown)dialog.Controls.Find("KeyCount", true).Single(); Equal(count.Value, 2m);
            var second = (ComboBox)dialog.Controls.Find("Key2", true).Single();
            Equal(second.DropDownStyle, ComboBoxStyle.DropDownList);
            Equal(second.Items.Cast<EditorKey>().Any(item => item.Label == "F1"), false);
            Equal(second.Items.Cast<EditorKey>().Any(item => item.Label == "?"), true);
            Equal(dialog.Controls.Find("Parameter0", true).Single().Text, Path.Combine(root, "source"));
            Equal(dialog.Controls.Find("Parameter1", true).Single().Text, Path.Combine(root, "destination"));
            second.SelectedItem = EditorShortcut.Choices.First(item => item.Label == "1");
            var output = Path.Combine(AppContext.BaseDirectory, "ui"); Directory.CreateDirectory(output);
            using (var bitmap = new Bitmap(dialog.Width, dialog.Height)) { dialog.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size)); bitmap.Save(Path.Combine(output, "BindingEditor-DarkOwl.png")); }
            var save = (Button)dialog.Controls.Find("SaveBinding", true).Single(); Equal(save.Enabled, true); save.PerformClick();
            if (dialog.DialogResult != DialogResult.OK) throw new Exception(dialog.Controls.Find("EditorStatus", true).Single().Text);
            }
            catch (Exception ex) { editorFailure = ex; dialog.DialogResult = DialogResult.Cancel; dialog.Close(); }
        };
        automate.Start();
        typeof(DataGridView).GetMethod("OnCellDoubleClick", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(table, [new DataGridViewCellEventArgs(0, 0)]);
        Application.DoEvents();
        if (editorFailure != null) throw new Exception("Editor automation failed.", editorFailure);
        if (saved == null) throw new Exception("The row editor did not save.");
        Equal(saved.Keys.Count, 2); Equal(saved.Keys[0], saved.Keys[1]); Equal(saved.Arguments[1], Path.Combine(root, "destination"));
        Equal(File.ReadAllText(path).StartsWith("# retained\n"), true);
        var refreshed = (DataGridView)workspace.Controls.Find("ConfigurationTable", true).Single();
        Equal(refreshed.Rows[0].Cells[0].Value, "Ctrl+Shift+Alt+1+1");
        using (var bitmap = new Bitmap(workspace.Width, workspace.Height)) { workspace.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size)); bitmap.Save(Path.Combine(AppContext.BaseDirectory, "ui", "Configuration-DarkOwl.png")); }
        workspace.Shutdown();
    }
}
