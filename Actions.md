# WinOps actions

## TL;DR

Use **Actions → Run** to run an action, **Actions → Edit** to edit its source, and **Actions → New** to create triggers. Save action source to compile/reload; failures go to WinOps.log. The QWERTY selector accepts one regular key plus any supported modifiers; Clear removes the regular key. The slow UI Automation scan runs once at startup; missing shortcut information remains unverified. See [README.md](README.md) for the programmer API and full instructions.

[Programmer API](docs/WinOps-API.md) · [Mouse recording/playback](docs/WinOps-Extras.md).

Generated from the last successfully loaded configuration and action files.

The tray's **Actions → Run** submenu lists every loaded action, including unbound ones. Click an action to run it; actions requiring a path open a file/folder input dialog with Browse. Descriptions below come from each action's read-only `Description` property.

WinOps runs in the system tray and optionally starts at sign-in. Right-click for **Actions → New → Hotkey**, **Hotkey+Mouse**, **Watch Folder**, or **Watch File**. Choose an action or **New Action…** to name an action and select a template by full path or Browse. Single-click the tray to open configuration; double-click to reload. The checked **Enabled** item toggles to **Stopped**, blocking new executions and discarding pending watch events. Existing executions finish. Save a top-level `Actions/*.cs` file to compile and reload it automatically. A failed reload keeps the previous working configuration active; see `WinOps.log` for details. Action exceptions are logged and later hotkeys remain usable. See [README.md](README.md) for configuration, templates, deployment, and limitations.

Folder actions receive `context.FolderPath`; file actions receive `context.FilePath` (absolute paths). Both also receive `ChangedPath` and `ChangeType`. Watches cover immediate children and coalesce bursts. The log contains only startup, shutdown, warnings, and errors. Click an error notification to open WinOps.log at the end. Config entries such as `=CopyTimestamp` declare an action without assigning a trigger. Use **Actions → Edit** for action code and **Actions → Templates** for templates. See [README.md](README.md) for template examples and watch setup.

| Action | Hotkey | Hotkey + mouse | Folder to watch | File to watch | Source |
| --- | --- | --- | --- | --- | --- |
| `CopyNewFilesToRight` | Unbound | — | — | — | [Actions/CopyNewFilesToRight.cs](Actions/CopyNewFilesToRight.cs) |
| `CopyTimestamp` | Unbound | — | — | — | [Actions/CopyTimestamp.cs](Actions/CopyTimestamp.cs) |
| `CopyWindowSummary` | `Ctrl+Shift+Alt+I` | — | — | — | [Actions/CopyWindowSummary.cs](Actions/CopyWindowSummary.cs) |
| `FileFingerprint` | `Ctrl+Shift+Alt+H` | — | — | `%USERPROFILE%\Documents\WinOps\Notes.txt` | [Actions/FileFingerprint.cs](Actions/FileFingerprint.cs) |
| `FolderSnapshot` | `Ctrl+Shift+Alt+S` | — | `%USERPROFILE%\Documents\WinOps\Inbox` | — | [Actions/FolderSnapshot.cs](Actions/FolderSnapshot.cs) |
| `MoveToOtherMonitor` | `Ctrl+Shift+Alt+Equals` | — | — | — | [Actions/MoveToOtherMonitor.cs](Actions/MoveToOtherMonitor.cs) |
| `OpenReportsFolder` | `Ctrl+Shift+Alt+R` | — | — | — | [Actions/OpenReportsFolder.cs](Actions/OpenReportsFolder.cs) |
| `PlayMouseClicks` | `Ctrl+Shift+Alt+J` | — | — | — | [Actions/PlayMouseClicks.cs](Actions/PlayMouseClicks.cs) |
| `RecordMouseClicks` | `Ctrl+Shift+Alt+Q` | — | — | — | [Actions/RecordMouseClicks.cs](Actions/RecordMouseClicks.cs) |
| `ToggleAlwaysOnTop` | `Ctrl+Shift+Alt+T` | — | — | — | [Actions/ToggleAlwaysOnTop.cs](Actions/ToggleAlwaysOnTop.cs) |

## CopyNewFilesToRight

Recursively copy missing files from Source to Destination, preserving relative folders. Replace an existing destination file only when it is smaller than its source. Equal-sized/larger files are unchanged. Creates missing directories; never deletes files. Manual runs prompt for Source and Destination; configured triggers accept two folder arguments.

Category: **FileSystem**. Manual input: **Source and destination folders**. See [copy rules and argument syntax](README.md#copy-new-files-to-the-right).

## CopyTimestamp

Copy the current local date, time, and UTC offset to the clipboard, ready to paste into notes, code, or messages.

Category: **Keyboard**. Manual input: **None**.

## CopyWindowSummary

Copy the foreground window's title, process, size, position, and current mouse coordinates to the clipboard for troubleshooting.

Category: **Common**. Manual input: **None**.

## FileFingerprint

Create or refresh a JSON report containing a file's SHA-256 fingerprint and size. A watched file's deletion is recorded too. Reports are saved under Documents/WinOps/Reports; source files are unchanged.

Category: **FileSystem**. Manual input: **File**.

Source watch path: `%USERPROFILE%\Documents\WinOps\Notes.txt`. Check interval: **Immediate change events** (hours:minutes:seconds). Edit `WatchPath` and `WatchInterval` in the action source to change them.

## FolderSnapshot

Create or refresh a JSON inventory of a folder's immediate children, including file sizes and UTC modification times. Reports are saved under Documents/WinOps/Reports; source files are unchanged.

Category: **FileSystem**. Manual input: **Folder**.

Source watch path: `%USERPROFILE%\Documents\WinOps\Inbox`. Check interval: **Immediate change events** (hours:minutes:seconds). Edit `WatchPath` and `WatchInterval` in the action source to change them.

## MoveToOtherMonitor

Move the foreground window to the next monitor, preserving maximized state and fitting its restored size to the destination working area.

Category: **Window**. Manual input: **None**.

## OpenReportsFolder

Open Documents/WinOps/Reports in Explorer to review folder snapshots and file fingerprints.

Category: **FileSystem**. Manual input: **None**.

## PlayMouseClicks

Replay a selected mouse-click JSON sequence once, after a three-second delay. Escape cancels. Coordinates are physical desktop pixels; use the same monitor layout and application state as the recording.

Category: **Mouse**. Manual input: **File**.

## RecordMouseClicks

Record left/right/middle click positions and pauses to a JSON file under Documents/WinOps/Macros. Starts after three seconds. Escape stops recording; the limit is 60 seconds. Does not record typed text or drags.

Category: **Mouse**. Manual input: **None**.

## ToggleAlwaysOnTop

Pin or unpin the foreground window above other windows without moving or resizing it.

Category: **Window**. Manual input: **None**.

`Equals` is the main keyboard `=/+` key; the default requires Ctrl, Shift, and Alt.
