// Renders the human-readable action catalog from successfully loaded metadata.
// It does not execute actions or re-read metadata getters while writing documentation.
using System.Text;

namespace WinOps;

public static class ActionDocumentationRenderer
{
    // Use cached metadata and resolved binding paths; this document represents the last successful reload.
    public static string Render(IEnumerable<string> actions, IReadOnlyList<Binding> bindings)
        => Render(actions.Select(name => new ActionMetadata(name, "", ActionCategory.Common, ActionInputKind.None)), bindings);

    // Use cached metadata and resolved binding paths; this document represents the last successful reload.
    public static string Render(IEnumerable<ActionMetadata> actions, IReadOnlyList<Binding> bindings)
    {
        var text = new StringBuilder("# WinOps actions\n\n");
        text.Append("## TL;DR\n\nUse **Actions → Run** to run an action, **Actions → Edit** to edit its source, and **Actions → New** to create triggers. New keyboard/mouse triggers and configuration-row edits share the same modifier/key/parameter editor. Only the chosen number of key boxes is shown. Settings contains Preferences, Log, Configuration and Help. Save action source to compile/reload; failures go to WinOps.log. The slow UI Automation scan runs once at startup; missing shortcut information remains unverified. See [README.md](README.md) for the programmer API and full instructions.\n\n");
        text.Append("[Programmer API](docs/WinOps-API.md) · [Mouse recording/playback](docs/WinOps-Extras.md).\n\n");
        text.Append("Keyboard sequences support one to three regular keys with the same modifiers on each press, for example `Ctrl+Shift+Alt+1+R=CopyNewFilesToRight(\"C:\\Source\",\"D:\\Destination\")`. Repeated keys such as `1+1` require distinct presses. Each next step has a 1.5-second timeout; ambiguous whole-shortcut prefixes are rejected. See [multi-key shortcuts](README.md#multi-key-shortcuts).\n\n");
        text.Append("Generated from the last successfully loaded configuration and action files.\n\n");
        text.Append("The tray's **Actions → Run** submenu lists every loaded action, including unbound ones. Click an action to run it; actions requiring a path open a file/folder input dialog with Browse. Descriptions below come from each action's read-only `Description` property.\n\n");
        text.Append("WinOps runs in the system tray and optionally starts at sign-in. Right-click for **Actions → New → Hotkey**, **Hotkey+Mouse**, **Watch Folder**, or **Watch File**. ");
        text.Append("Choose an action or **New Action…** to name an action and select a template by full path or Browse. Single-click the tray to open **Will’s WinOps**; double-click to reload. **Settings → Help** opens the documentation. Sidebar expansion is remembered between sessions, with Actions or Templates always expanded. ");
        text.Append("The checked **Enabled** item toggles to **Stopped**, blocking new executions and discarding pending watch events. Existing executions finish. ");
        text.Append("Save a top-level `Actions/*.cs` file to compile and reload it automatically. A failed reload keeps the previous working configuration active; see `WinOps.log` for details. ");
        text.Append("Action exceptions are logged and later hotkeys remain usable. See [README.md](README.md) for configuration, templates, deployment, and limitations.\n\n");
        text.Append("Folder actions receive `context.FolderPath`; file actions receive `context.FilePath` (absolute paths). Both also receive `ChangedPath` and `ChangeType`. Watches cover immediate children and coalesce bursts. ");
        text.Append("The log contains only startup, shutdown, warnings, and errors. Click an error notification to open WinOps.log at the end. Config entries such as `=CopyTimestamp` declare an action without assigning a trigger. Use **Actions → Edit** for action code and **Actions → Templates** for templates. See [README.md](README.md) for template examples and watch setup.\n\n");
        text.Append("| Action | Hotkey | Hotkey + mouse | Folder to watch | File to watch | Source |\n");
        text.Append("| --- | --- | --- | --- | --- | --- |\n");
        var metadata = actions.OrderBy(a => a.Name, StringComparer.Ordinal).ToArray();
        foreach (var action in metadata)
        {
            var name = action.Name;
            var items = bindings.Where(b => b.ActionName == name).ToArray();
            string Column(TriggerKind kind) => string.Join(", ", items.Where(b => b.Kind == kind).Select(b => $"`{b.Text}`")) is { Length: > 0 } value ? value : "—";
            text.Append($"| `{name}` | {(!items.Any(binding => binding.HasTrigger) ? "Unbound" : Column(TriggerKind.Hotkey))} | {Column(TriggerKind.HotkeyMouse)} | {Column(TriggerKind.WatchFolder)} | {Column(TriggerKind.WatchFile)} | [Actions/{name}.cs](Actions/{name}.cs) |\n");
        }
        foreach (var action in metadata)
        {
            var input = action.Input switch { ActionInputKind.FolderPair => "Source and destination folders", ActionInputKind.FolderOrFile => "Folder or file", _ => action.Input.ToString() };
            text.Append($"\n## {action.Name}\n\n{action.Description}\n\nCategory: **{action.Category}**. Manual input: **{input}**.\n");
            if (action.Parameters.Count > 0)
                text.Append("\nConfiguration parameters (in order): " + string.Join(", ", action.Parameters.Select(p => $"`{p.Name}` ({(p.Input == ActionInputKind.None ? "text" : p.Input.ToString())})")) + ". Edit them by double-clicking the action's configuration row.\n");
            if (action.Watch is { } watch)
                text.Append($"\nSource watch path: `{watch.Path}`. Check interval: **{(watch.Interval == TimeSpan.Zero ? "Immediate change events" : $"{(int)watch.Interval.TotalHours:00}:{watch.Interval.Minutes:00}:{watch.Interval.Seconds:00}")}** (hours:minutes:seconds). Edit `WatchPath` and `WatchInterval` in the action source to change them.\n");
        }
        text.Append("\n`Equals` is the main keyboard `=/+` key; the default requires Ctrl, Shift, and Alt.\n");
        return text.ToString();
    }

}
