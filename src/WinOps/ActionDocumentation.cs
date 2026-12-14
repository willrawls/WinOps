using System.Text;

namespace WinOps;

public static class ActionDocumentation
{
    public static string Render(IEnumerable<string> actions, IReadOnlyList<Binding> bindings)
    {
        var text = new StringBuilder("# WinOps actions\n\n");
        text.Append("Generated from the last successfully loaded configuration and action files.\n\n");
        text.Append("WinOps runs in the system tray and optionally starts at sign-in. Edit `WinOps.config` to bind hotkeys to action class/file names. ");
        text.Append("Save a top-level `Actions/*.cs` file to compile and reload it automatically. A failed reload keeps the previous working configuration active; see `WinOps.log` for details. ");
        text.Append("Action exceptions are logged and later hotkeys remain usable. See [README.md](README.md) for configuration, templates, deployment, and limitations.\n\n");
        text.Append("Only keyboard hotkey triggers are implemented in this version. Mouse combinations and file/folder watches are reserved for future actions and are shown as —. ");
        text.Append("The watcher for live source/config reload is internal to WinOps and is not an action trigger.\n\n");
        text.Append("| Action | Hotkey | Hotkey + mouse | Folder to watch | File to watch | Source |\n");
        text.Append("| --- | --- | --- | --- | --- | --- |\n");
        var names = actions.Order(StringComparer.Ordinal).ToArray();
        foreach (var name in names)
        {
            var keys = bindings.Where(b => b.ActionName == name).Select(b => $"`{b.Text}`");
            var hotkeys = string.Join(", ", keys);
            text.Append($"| `{name}` | {(hotkeys.Length == 0 ? "Unbound" : hotkeys)} | — | — | — | [Actions/{name}.cs](Actions/{name}.cs) |\n");
        }
        if (names.Contains("MoveToOtherMonitor"))
            text.Append("\n`MoveToOtherMonitor` moves the foreground window to the next monitor, preserving maximized state and fitting the normal bounds to its working area.\n");
        text.Append("\n`Equals` is the main keyboard `=/+` key; the default requires Ctrl, Shift, and Alt.\n");
        return text.ToString();
    }

    public static void Write(string directory, IEnumerable<string> actions, IReadOnlyList<Binding> bindings)
    {
        var path = Path.Combine(directory, "Actions.md");
        var content = Render(actions, bindings);
        if (File.Exists(path) && File.ReadAllText(path, Encoding.UTF8) == content) return;
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, content, new UTF8Encoding(false));
        File.Move(temporary, path, true);
    }
}
