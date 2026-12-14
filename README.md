# WinOps

A .NET 11 Windows tray utility with configurable keyboard, mouse, folder, and file triggers. Actions are individual C# files compiled at startup and reloaded when saved. Installed at `C:\Data\code\local\WinOps`.

## Getting started

1. Run `WinOps.exe`. WinOps appears in the notification area; Windows may put its icon behind the tray's **Show hidden icons** arrow.
2. Press **Ctrl + Shift + Alt + =** to move the foreground window to the other monitor. With more than two monitors, the action cycles left-to-right, then top-to-bottom. One monitor is a no-op. Maximized windows remain maximized.
3. **Single-click** the tray icon to edit `WinOps.config`. There is a short delay so WinOps can distinguish a double-click. **Double-click** to reload without opening an editor. **Right-click** for the menu.
4. The checked **Enabled** menu item means triggers can run. Click it to switch to unchecked **Stopped**. This releases keyboard hotkeys, blocks mouse/watch triggers, and discards pending watch events. An action already executing finishes. Click **Stopped** to enable again. This choice survives a restart.
5. **Run at sign-in** controls the current user's Startup shortcut. It is enabled in the installed copy. No administrator rights are required.

The **Actions** submenu lists every loaded action, including actions without a trigger. Hover to read its description and click to run it. An ellipsis means the action asks for a path; the dialog offers the appropriate file/folder browser and remembers the selected directory. Cancel runs nothing. Manual actions respect **Stopped**. Window actions target the application window used before opening the tray menu.

The Actions submenu displays configured keyboard/mouse shortcuts in an aligned column to the right of each action name. All assigned shortcuts are shown; watch-only or unbound actions have no keyboard shortcut text. These are display labels, not additional shortcut registrations.

## Included actions and default triggers

Run `Initialize-Samples.ps1` once when using a fresh checkout; publishing also runs it. It creates `%USERPROFILE%\Documents\WinOps\Inbox`, `Reports`, and a sample `Notes.txt`, preserving existing notes. Reports live outside the watched inbox, so their creation does not trigger another snapshot.

| Action | Category | Default trigger | Manual input |
| --- | --- | --- | --- |
| `MoveToOtherMonitor` | Window | Ctrl+Shift+Alt+Equals | None |
| `ToggleAlwaysOnTop` | Window | Ctrl+Shift+Alt+T | None |
| `CenterMouseOnWindow` (currently disabled) | Mouse | Ctrl+Shift+Alt+M; Ctrl+Shift+Alt+MiddleClick (inactive) | None |
| `CopyTimestamp` | Keyboard | Ctrl+Shift+Alt+D | None; copies date/time and UTC offset |
| `CopyWindowSummary` | Common | Ctrl+Shift+Alt+I | None; copies window/process/mouse details |
| `OpenReportsFolder` | FileSystem | Ctrl+Shift+Alt+R | None |
| `FolderSnapshot` | FileSystem | Ctrl+Shift+Alt+S; watches the sample Inbox | Folder |
| `FileFingerprint` | FileSystem | Ctrl+Shift+Alt+H; watches the sample Notes.txt | File |

Folder snapshots list immediate children, sizes, and UTC modification times. File fingerprints record SHA-256, size, and deletion/recreation. Both write JSON reports in `%USERPROFILE%\Documents\WinOps\Reports` and leave source files unchanged. Automatic watch updates are quiet; manual/hotkey runs notify you when a report is ready. Use `OpenReportsFolder` to review them. Current bindings and descriptions are generated into `Actions.md` from the loaded configuration and code.

Text, configuration, and C# files open in Notepad++ when it can be found through Windows App Paths, PATH, or common installation folders; otherwise Notepad is used. Markdown opens with the registered `.md` handler. If there is no handler, WinOps tries MarkText, then the text-editor fallback. Folders open in Explorer.

## Create a trigger through the tray menu

Right-click the tray icon, open **New**, and choose:

| Menu item | Information requested | What runs the action |
| --- | --- | --- |
| **Hotkey** | Modifier checkboxes, key, action | Pressing the selected combination |
| **Hotkey+Mouse** | Modifiers, optional held key, mouse button, action | Clicking that button while the selected modifiers/key are held |
| **Watch Folder** | Folder path and action | A child file/folder is created, changed, deleted, or renamed |
| **Watch File** | Full file path and action | That file changes, is replaced, is deleted, or is recreated |

Dialogs have wide, resizable path fields. Hover over a path to see it in a tooltip. The initial working folder is `%USERPROFILE%\Documents\WinOps`, created if needed. Choosing another directory in a browser, or successfully creating a watch with a typed path, remembers that directory for future dialogs and program runs. A custom template selected or typed for a keyboard/mouse action also remembers its containing directory. Built-in template choices alone do not change the working folder.

The **Key** label sits to the left of the key dropdown. Changing a key, modifier, or mouse button immediately checks the combination. **White on pink** means an existing WinOps mapping, a Windows registration failure, a known common shortcut risk, or invalid input; Create is disabled. `Ctrl+Equals` and other common zoom/editing/tab/window shortcuts are flagged even if Windows allows registration. Hover over the status for details.

**Yellow on blue** says **Key is available for global registration**, not that it is unused in every application. Windows checks registered global hotkeys; applications can handle local shortcuts or keyboard hooks without registering them. WinOps cannot enumerate all of those, so the dialog displays this limitation. The common-shortcut list is a risk check, not proof of which running application owns a combination. Mouse checks cover WinOps mappings only. Saving checks availability again.

Choose an existing action from the dropdown, or select **New Action…**:

1. Enter a C# class/file name such as `ReviewDownloads`, without `.cs`.
2. Choose a bundled template in the editable template dropdown, type a full `.cs` template path, or use **Browse**. The defaults are Keyboard for Hotkey, Mouse for Hotkey+Mouse, and FileSystem for watches.
3. Click **Create**. WinOps validates the trigger, checks new keyboard hotkeys for conflicts, renames the template's class and constructor, compiles it, creates `Actions\ReviewDownloads.cs`, and appends the binding to `WinOps.config`.
4. The new action source opens in the editor. Implement its work and save. WinOps compiles and reloads the new version automatically.

Existing files are never overwritten by **New Action**. Compilation/validation failures leave the action and config files unchanged. You can cancel a dialog without creating anything.

## Templates and action context

Each template contains a public class implementing `IWinOpsAction`, a public parameterless constructor (implicit by default), and useful imports:

`Description` is required, must be nonempty, and has no public setter. The compiler and loader enforce the contract. `Category` and `Input` are optional interface members defaulting to `Common` and `None`; bundled templates show explicit choices. For example:

```csharp
public sealed class ReadSelectedFile : IWinOpsAction
{
    public string Description => "Read the selected UTF-8 text file.";
    public ActionCategory Category => ActionCategory.FileSystem;
    public ActionInputKind Input => ActionInputKind.File;

    public void Execute(ActionContext context)
    {
        var text = File.ReadAllText(context.FilePath!, Encoding.UTF8);
        context.Notify($"Read {text.Length} characters.");
    }
}
```

The known interface is defined in [Contracts.cs](src/WinOps/Contracts.cs). Input kinds are `None`, `Folder`, `File`, and `FolderOrFile`. Menu runs prompt for declared inputs; keyboard/mouse triggers prompt when no path was supplied. Watch triggers provide paths directly and never open input dialogs. Binding an action requiring a file to a folder watch (or the reverse) is rejected.

Descriptions, category, and input are read after compilation and cached for documentation and menus. Keep constructors and metadata getters quick and free of side effects. Existing custom actions need to add `public string Description => "What this action does.";` before they can reload with this version.

Common imports in every template:

```csharp
using System;                     // Basic types
using System.Collections.Generic;
using System.ComponentModel;      // Win32Exception
using System.Diagnostics;
using System.Drawing;             // Point, Rectangle
using System.IO;
using System.Linq;
using System.Runtime.InteropServices; // DllImport, Marshal
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;       // Screen, Cursor, Keys
using WinOps;
```

The following are abbreviated excerpts; the actual template files include their classes, imports, and any native declarations.

**Mouse.cs** — reads cursor coordinates; assign `Cursor.Position` to move it:

```csharp
public void Execute(ActionContext context)
{
    var position = Cursor.Position;
    context.Log($"Mouse: {position.X}, {position.Y}"); // Diagnostic trace only
}
```

**Keyboard.cs** — samples keyboard state without sending keystrokes:

```csharp
public void Execute(ActionContext context)
{
    var shiftDown = (GetAsyncKeyState((int)Keys.ShiftKey) & 0x8000) != 0;
    context.Log($"Shift down: {shiftDown}");
}
// The template includes the user32 GetAsyncKeyState declaration.
```

**FileSystem.cs** — a file action receives a full path; a folder action receives its selected folder:

```csharp
public void Execute(ActionContext context)
{
    if (context.FilePath is string watchedFile)
    {
        if (File.Exists(watchedFile))
            context.Log(File.ReadAllText(watchedFile, Encoding.UTF8));
        return; // A delete event may mean the file no longer exists.
    }
    var folder = context.FolderPath ?? AppContext.BaseDirectory;
    foreach (var file in Directory.EnumerateFiles(folder))
        context.Log(Path.GetFileName(file));
}
```

**Common.cs** — combines mouse, keyboard, and file-system reads:

```csharp
public void Execute(ActionContext context)
{
    var position = Cursor.Position;
    var shiftDown = (GetAsyncKeyState((int)Keys.ShiftKey) & 0x8000) != 0;
    var folder = context.FolderPath
        ?? (context.FilePath is string file ? Path.GetDirectoryName(file)! : AppContext.BaseDirectory);
    var fileCount = Directory.EnumerateFiles(folder).Count();
    context.Log($"Mouse: {position}; Shift: {shiftDown}; files: {fileCount}");
}
```

| Context property | Meaning |
| --- | --- |
| `ForegroundWindow` | Window handle captured when the trigger is dispatched |
| `TriggerKind` | Hotkey, HotkeyMouse, WatchFolder, or WatchFile |
| `IsManual` | True when selected from the tray Actions menu |
| `DataDirectory` | Default Documents/WinOps data/report root |
| `FolderPath` | Absolute selected folder path for Watch Folder; otherwise null |
| `FilePath` | Absolute selected full file path for Watch File; otherwise null |
| `ChangedPath` | Full path from the last coalesced filesystem event |
| `ChangeType` | Created, Changed, Deleted, or Renamed; null for input triggers |
| `Log(message)` | Diagnostic trace output; never writes routine output to WinOps.log |
| `Warning(message)` | Writes an explicit warning to WinOps.log |
| `Error(message)` | Writes an explicit error to WinOps.log |
| `Notify(message)` | Shows an informational tray notification without logging routine success |
| `CopyText(text)` | Copies text through the host's UI/STA thread |

Use `Encoding.UTF8` for text I/O. Templates are examples and are not active actions until copied into `Actions` and bound. Saving a template does not change actions already created from it. Sources compile independently, so each action includes its own helpers and explicit using statements. Extra dependency packages and shared source files are not supported in this version.

## Configuration format

One binding per line. Blank lines and lines starting with `#` or `;` are ignored. These examples show the four forms; watch targets must exist before the configuration can load:

```ini
Ctrl+Shift+Alt+Equals=MoveToOtherMonitor
HotkeyMouse:Ctrl+Alt+MiddleClick=MouseAction
WatchFolder:%USERPROFILE%\Documents\WinOps=ReviewFolder
WatchFile:%USERPROFILE%\Documents\WinOps\example.txt=ReviewFile
```

Mouse combinations can include a held keyboard key, for example `HotkeyMouse:Ctrl+Alt+K+LeftClick=MouseAction`. This is a held combination, not a sequence. Mouse buttons are `LeftClick`, `RightClick`, `MiddleClick`, `XButton1`, and `XButton2`. The click also reaches the target application. Mouse combinations cannot be exclusively reserved, so conflicts with shortcuts in other programs cannot be detected.

Modifiers: `Ctrl`/`Control`, `Alt`, `Shift`, `Win`/`Windows`. Keyboard hotkeys require one or more modifiers and one key. Supported keys include letters, digits, `F1`–`F24` except Windows-reserved `F12`, `Numpad0`–`Numpad9`, `Equals`/`OemPlus`, `Minus`, `Space`, `Tab`, `Enter`, `Escape`, `Backspace`, `Delete`, `Insert`, `Home`, `End`, `PageUp`, `PageDown`, arrows, `Comma`, `Period`, `Slash`, `Backslash`, `Semicolon`, `Quote`, `Backtick`, `LeftBracket`, and `RightBracket`.

`Equals` is the main keyboard `=/+` virtual key; punctuation follows the keyboard layout. A literal equals also works: `Ctrl+Shift+Alt+==MoveToOtherMonitor`. The last equals separates the action. Action names are case-sensitive and must match the class and `.cs` filename. Duplicate normalized triggers are rejected.

## Reloading, watches, and errors

`Actions\Disabled` is an archive: all files there, including nested files, are excluded from action compilation, menus, documentation, and execution. Bindings for archived `.cs` filenames stay in `WinOps.config` but are inactive and do not reserve keys or create watches. Even invalid C# in Disabled is harmless. Move an action back directly into `Actions` to compile and restore its bindings; normal validation and hotkey-conflict checks still apply. An active source with the same filename takes precedence over an archived copy. Unknown action names that are not archived still produce errors.

Moving files into/out of Disabled reloads the active configuration automatically. Editing an archived file's contents does not reload it. `CenterMouseOnWindow.cs` has been moved there, so its keyboard and mouse triggers are currently inactive.

Archiving an action releases its triggers even if another action has a compilation error. An invocation already executing can finish; archived actions cannot be started again. Other working actions retain their last valid versions if the rest of the reload fails.

Saving `WinOps.config` or a top-level `Actions\*.cs` file reloads after 650 ms of quiet time. Create/delete/rename and editor replacement saves are supported. Only changed source files are recompiled. A rejected reload retains the previous complete working configuration. Startup errors leave WinOps in the tray so saving a correction can repair it.

Watches cover immediate children, without recursive subfolder monitoring. Filesystem bursts are coalesced for 350 ms per watch; an action receives the most recent event's path/type. A folder action should scan its folder when it needs to account for an entire burst. File watches include editor replace-on-save operations and subsequent recreation of a deleted file. If a watched folder or its parent becomes unavailable, WinOps logs a warning; restore the path and reload. Host-generated logs, state/status/preferences, and Actions.md are excluded from action watches to avoid self-trigger loops.

Actions run on a worker thread, one at a time. A trigger arriving while another action runs is skipped with a warning. Action exceptions are logged, a notification appears, and later actions can still run. A source reload does not interrupt an action already running. WinForms UI work inside an action needs its own UI thread.

`WinOps.log` contains **startup, shutdown, warnings, and errors only**. Successful reloads, normal executions, editor opens, and ordinary toggles are silent. Full exception and compiler details go in the log. It rotates at 2 MiB, keeping three prior logs. `WinOps.state.json`, `WinOps.dialogs.json`, and `WinOps.status.json` hold local toggle state, the remembered directory, and the current runtime status; these and logs are excluded from Git.

`Actions.md` is regenerated after a successful reload and lists every available action with its hotkey, mouse combination, watched folder, or watched file. Use the tray's documentation commands to open this guide or that list.

Actions are trusted local C# code, not sandboxed scripts. Ordinary exception handling cannot contain process termination, stack overflow, native corruption, or a permanently blocked action. The move action may be unable to move elevated applications. A synced action source folder propagates executable code changes between machines.

## Build, test, and update

Requires Windows and the .NET 11 SDK to build. The published x64 app requires the .NET 11 Windows Desktop Runtime. Roslyn is included; the SDK is not required for live action compilation.

```powershell
dotnet build .\src\WinOps\WinOps.csproj -c Release -p:RestoreLockedMode=true
dotnet run --project .\tests\WinOps.Tests\WinOps.Tests.csproj -c Release
# Optional local UI/input tests; use dedicated test windows.
dotnet run --project .\tests\WinOps.Tests\WinOps.Tests.csproj -c Release -- --ui --desktop
# Exit the tray app first; existing config/actions are preserved.
.\Publish.ps1
.\tests\Smoke.ps1
```

For CLI checks use `Start-Process -Wait -PassThru` because WinOps is a GUI executable. Exit the running copy before checking hotkey availability:

```powershell
$result = Start-Process .\WinOps.exe -ArgumentList '--validate' -Wait -PassThru
$result.ExitCode # 0 = valid, 1 = error; failures go in WinOps.log
Start-Process .\WinOps.exe -ArgumentList '--check-hotkeys' -Wait -PassThru
Start-Process .\WinOps.exe -ArgumentList '--install-startup' -Wait
Start-Process .\WinOps.exe -ArgumentList '--uninstall-startup' -Wait
```

The original sunny-window icon is embedded in the executable, dialogs, and tray, with pause/error badges for stopped/error states. Its vector drawing and multi-resolution ICO assets can be regenerated with `Tools\Generate-Icons.ps1`.

## Windows API references

- [RegisterHotKey](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-registerhotkey)
- [Application-local keyboard accelerators](https://learn.microsoft.com/en-us/windows/win32/menurc/about-keyboard-accelerators)
- [Low-level mouse hooks](https://learn.microsoft.com/en-us/windows/win32/winmsg/lowlevelmouseproc)
- [WINDOWPLACEMENT and workspace coordinates](https://learn.microsoft.com/en-us/windows/win32/api/winuser/ns-winuser-windowplacement)
