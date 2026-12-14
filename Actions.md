# WinOps actions

Generated from the last successfully loaded configuration and action files.

WinOps runs in the system tray and optionally starts at sign-in. Right-click for **New → Hotkey**, **Hotkey+Mouse**, **Watch Folder**, or **Watch File**. Choose an action or **New Action…** to name an action and select a template by full path or Browse. Single-click the tray to open configuration; double-click to reload. The checked **Enabled** item toggles to **Stopped**, blocking new executions and discarding pending watch events. Existing executions finish. Save a top-level `Actions/*.cs` file to compile and reload it automatically. A failed reload keeps the previous working configuration active; see `WinOps.log` for details. Action exceptions are logged and later hotkeys remain usable. See [README.md](README.md) for configuration, templates, deployment, and limitations.

Folder actions receive `context.FolderPath`; file actions receive `context.FilePath` (absolute paths). Both also receive `ChangedPath` and `ChangeType`. Watches cover immediate children and coalesce bursts. The log contains only startup, shutdown, warnings, and errors. See [README.md](README.md) for the new-user guide and abbreviated examples of all four templates.

| Action | Hotkey | Hotkey + mouse | Folder to watch | File to watch | Source |
| --- | --- | --- | --- | --- | --- |
| `MoveToOtherMonitor` | `Ctrl+Shift+Alt+Equals` | — | — | — | [Actions/MoveToOtherMonitor.cs](Actions/MoveToOtherMonitor.cs) |

`MoveToOtherMonitor` moves the foreground window to the next monitor, preserving maximized state and fitting the normal bounds to its working area.

`Equals` is the main keyboard `=/+` key; the default requires Ctrl, Shift, and Alt.
