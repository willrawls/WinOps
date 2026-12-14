// Recent-path scenarios use isolated preferences and dedicated files; Ctrl+Del is dispatched without input injection.
using System.Reflection;
using System.Text.Json;
using WinOps;

internal static partial class Program
{
    private static void HistoryChecks(string[] args)
    {
        Check("Recent paths retain ten per kind, promote duplicates and preserve the remembered directory", () =>
        {
            var root = Fixture("history-capacity");
            var preferences = new DialogPreferences(root); preferences.RememberDirectory(root);
            for (var i = 0; i < 12; i++) preferences.RememberPath(Path.Combine(root, "file" + i + ".txt"), false);
            Equal(preferences.RecentPaths(false).Count, 10);
            Equal(preferences.RecentPaths(false)[0], Path.Combine(root, "file11.txt"));
            Equal(preferences.RecentPaths(false).Contains(Path.Combine(root, "file0.txt")), false);
            preferences.RememberPath(Path.Combine(root, "file5.txt"), false);
            Equal(preferences.RecentPaths(false)[0], Path.Combine(root, "file5.txt"));
            Equal(preferences.RecentPaths(false).Count, 10);
            preferences.RememberPath(root, true);
            Equal(preferences.RecentPaths(true).Single(), root);
            Equal(new DialogPreferences(root).CurrentDirectory(), root);
            Equal(new DialogPreferences(root).RecentPaths(false).Count, 10);
        });
        Check("Old preferences load and removing a recent path never deletes its file", () =>
        {
            var root = Fixture("history-migration");
            File.WriteAllText(Path.Combine(root, "WinOps.dialogs.json"), JsonSerializer.Serialize(new { LastDirectory = root }));
            var preferences = new DialogPreferences(root);
            Equal(preferences.RecentPaths(false).Count, 0); Equal(preferences.CurrentDirectory(), root);
            var file = Path.Combine(root, "keep.txt"); File.WriteAllText(file, "keep");
            preferences.RememberPath(file, false); preferences.ForgetPath(file.ToUpperInvariant(), false);
            Equal(new DialogPreferences(root).RecentPaths(false).Count, 0);
            Equal(File.ReadAllText(file), "keep");
        });
        if (!args.Contains("--ui")) return;
        Check("New action Create stays disabled while its name is blank", () =>
        {
            var root = Fixture("new-name-validation");
            using var dialog = new NewTriggerDialog(root, TriggerKind.Hotkey, _ => { }, checkAvailability: _ => new(true, "unverified"));
            dialog.Show(); Application.DoEvents();
            var actions = (ComboBox)dialog.Controls.Find("Action", true).Single(); actions.SelectedIndex = actions.Items.Count - 1;
            ((ShortcutKeyboard)dialog.Controls.Find("ShortcutKeyboard", true).Single()).SelectedKey = "F23";
            var create = (Button)dialog.Controls.Find("CreateTrigger", true).Single(); Equal(create.Enabled, false);
            var name = (TextBox)dialog.Controls.Find("NewActionName", true).Single(); name.Text = "ChosenAction"; Equal(create.Enabled, true);
            name.Text = ""; Equal(create.Enabled, false); dialog.Close();
        });
        Check("Ctrl+Del removes the selected dropdown entry persistently without deleting data", () =>
        {
            var root = Fixture("history-dropdown"); var file = Path.Combine(root, "keep.txt"); File.WriteAllText(file, "keep");
            var preferences = new DialogPreferences(root); preferences.RememberPath(file, false);
            using var form = new Form();
            using var combo = new PathHistoryComboBox(preferences, () => false) { Dock = DockStyle.Top };
            form.Controls.Add(combo); form.Show(); Application.DoEvents(); combo.ReloadHistory(); combo.SelectedIndex = 0;
            var method = typeof(PathHistoryComboBox).GetMethod("ProcessCmdKey", BindingFlags.Instance | BindingFlags.NonPublic)!;
            object[] parameters = [Message.Create(combo.Handle, 0x100, (nint)Keys.Delete, 0), Keys.Control | Keys.Delete];
            Equal((bool)method.Invoke(combo, parameters)!, true);
            Equal(combo.Items.Count, 0); Equal(new DialogPreferences(root).RecentPaths(false).Count, 0); Equal(File.Exists(file), true);
            form.Close();
        });
    }
}
