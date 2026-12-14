// Renders the human-readable action catalog from successfully loaded metadata.
// It does not execute actions or re-read metadata getters while writing documentation.
using System.Text;

namespace WinOps;

public static class ActionDocumentation
{
    // Use cached metadata and resolved binding paths; this document represents the last successful reload.
    public static string Render(IEnumerable<string> actions, IReadOnlyList<Binding> bindings)
        => Render(actions.Select(name => new ActionMetadata(name, "", ActionCategory.Common, ActionInputKind.None)), bindings);

    // Use cached metadata and resolved binding paths; this document represents the last successful reload.
    public static string Render(IEnumerable<ActionMetadata> actions, IReadOnlyList<Binding> bindings)
    {
        var text = new StringBuilder("# WinOps actions\n\n");
        text.Append("## TL;DR\n\nUse **Run Action** to run an action, **Edit Action** to edit its source, and **New** to create triggers. Save action source to compile/reload; failures go to WinOps.log. The QWERTY selector accepts one regular key plus any supported modifiers; Clear removes the regular key. The slow UI Automation scan runs once at startup; missing shortcut information remains unverified. See [README.md](README.md) for the programmer API and full instructions.\n\n");
        text.Append("Generated from the last successfully loaded configuration and action files.\n\n");
        text.Append("The tray's **Run Action** submenu lists every loaded action, including unbound ones. Click an action to run it; actions requiring a path open a file/folder input dialog with Browse. Descriptions below come from each action's read-only `Description` property.\n\n");
        text.Append("WinOps runs in the system tray and optionally starts at sign-in. Right-click for **New → Hotkey**, **Hotkey+Mouse**, **Watch Folder**, or **Watch File**. ");
        text.Append("Choose an action or **New Action…** to name an action and select a template by full path or Browse. Single-click the tray to open configuration; double-click to reload. ");
        text.Append("The checked **Enabled** item toggles to **Stopped**, blocking new executions and discarding pending watch events. Existing executions finish. ");
        text.Append("Save a top-level `Actions/*.cs` file to compile and reload it automatically. A failed reload keeps the previous working configuration active; see `WinOps.log` for details. ");
        text.Append("Action exceptions are logged and later hotkeys remain usable. See [README.md](README.md) for configuration, templates, deployment, and limitations.\n\n");
        text.Append("Folder actions receive `context.FolderPath`; file actions receive `context.FilePath` (absolute paths). Both also receive `ChangedPath` and `ChangeType`. Watches cover immediate children and coalesce bursts. ");
        text.Append("The log contains only startup, shutdown, warnings, and errors. Use **Edit Action** for action code and **Edit Template** for templates. See [README.md](README.md) for template examples and watch setup.\n\n");
        text.Append("| Action | Hotkey | Hotkey + mouse | Folder to watch | File to watch | Source |\n");
        text.Append("| --- | --- | --- | --- | --- | --- |\n");
        var metadata = actions.OrderBy(a => a.Name, StringComparer.Ordinal).ToArray();
        foreach (var action in metadata)
        {
            var name = action.Name;
            var items = bindings.Where(b => b.ActionName == name).ToArray();
            string Column(TriggerKind kind) => string.Join(", ", items.Where(b => b.Kind == kind).Select(b => $"`{b.Text}`")) is { Length: > 0 } value ? value : "—";
            text.Append($"| `{name}` | {(items.Length == 0 ? "Unbound" : Column(TriggerKind.Hotkey))} | {Column(TriggerKind.HotkeyMouse)} | {Column(TriggerKind.WatchFolder)} | {Column(TriggerKind.WatchFile)} | [Actions/{name}.cs](Actions/{name}.cs) |\n");
        }
        foreach (var action in metadata)
        {
            text.Append($"\n## {action.Name}\n\n{action.Description}\n\nCategory: **{action.Category}**. Manual input: **{(action.Input == ActionInputKind.FolderOrFile ? "Folder or file" : action.Input.ToString())}**.\n");
            if (action.Watch is { } watch)
                text.Append($"\nSource watch path: `{watch.Path}`. Check interval: **{(watch.Interval == TimeSpan.Zero ? "Immediate change events" : $"{(int)watch.Interval.TotalHours:00}:{watch.Interval.Minutes:00}:{watch.Interval.Seconds:00}")}** (hours:minutes:seconds). Edit `WatchPath` and `WatchInterval` in the action source to change them.\n");
        }
        text.Append("\n`Equals` is the main keyboard `=/+` key; the default requires Ctrl, Shift, and Alt.\n");
        return text.ToString();
    }

    // Avoid watcher churn when the text is unchanged; replace the destination atomically when it changes.
    public static void Write(string directory, IEnumerable<string> actions, IReadOnlyList<Binding> bindings)
        => Write(directory, actions.Select(name => new ActionMetadata(name, "", ActionCategory.Common, ActionInputKind.None)), bindings);

    // Avoid watcher churn when the text is unchanged; replace the destination atomically when it changes.
    public static void Write(string directory, IEnumerable<ActionMetadata> actions, IReadOnlyList<Binding> bindings)
    {
        var path = Path.Combine(directory, "Actions.md");
        var content = Render(actions, bindings);
        if (File.Exists(path) && File.ReadAllText(path, Encoding.UTF8) == content) return;
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, content, new UTF8Encoding(false));
        File.Move(temporary, path, true);
    }
}
