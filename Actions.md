# WinOps actions

Generated from the last successfully loaded configuration and action files.

WinOps runs in the system tray and optionally starts at sign-in. Edit `WinOps.config` to bind hotkeys to action class/file names. Save a top-level `Actions/*.cs` file to compile and reload it automatically. A failed reload keeps the previous working configuration active; see `WinOps.log` for details. Action exceptions are logged and later hotkeys remain usable. See [README.md](README.md) for configuration, templates, deployment, and limitations.

Only keyboard hotkey triggers are implemented in this version. Mouse combinations and file/folder watches are reserved for future actions and are shown as —. The watcher for live source/config reload is internal to WinOps and is not an action trigger.

| Action | Hotkey | Hotkey + mouse | Folder to watch | File to watch | Source |
| --- | --- | --- | --- | --- | --- |
| `MoveToOtherMonitor` | `Ctrl+Shift+Alt+Equals` | — | — | — | [Actions/MoveToOtherMonitor.cs](Actions/MoveToOtherMonitor.cs) |

`MoveToOtherMonitor` moves the foreground window to the next monitor, preserving maximized state and fitting the normal bounds to its working area.

`Equals` is the main keyboard `=/+` key; the default requires Ctrl, Shift, and Alt.
