# WinOps

## TL;DR

Programmers: [WinOps.dll API](docs/WinOps-API.md) · [WinOps.Extras.dll](docs/WinOps-Extras.md) · [action code audit](docs/Action-Refactoring.md)

- Run WinOps from `C:\Data\local\code\WinOps`. Single-click the tray icon to open **Will’s WinOps**; double-click to reload; right-click for the menu.
- **Actions → New → Hotkey / Hotkey+Mouse** uses the same shortcut/action/parameter editor as configuration-row editing. Choose modifiers and one to three letter/digit/symbol keys (zero or one held key for mouse gestures).
- **Actions → Run** runs an action; **Actions → Edit** edits its C# source; **Actions → Templates** changes future action copies. **Stopped** prevents new execution.
- Write one class per `Actions/*.cs`, implementing `IWinOpsAction`; use `ActionContext` for paths, the captured window, notifications, logging and clipboard access. Save to compile/reload. See the programmer reference below.
- One **slow startup UI Automation scan** begins after 10 seconds and never repeats that launch. Dialogs read its accumulated results without starting another scan. Undetected, inaccessible and later-opened application shortcuts stay **unverified**.
- `WinOps.log` contains startup, shutdown, warnings and errors. Compilation failures retain the previous working action. NETGEAR/Bitdefender has blocked this application's behavior locally; pacing is not proof that the security alert is resolved. Leave security settings intact and review any new alert manually.

A .NET 11 Windows tray utility with configurable keyboard, mouse, folder, and file triggers. Actions are individual C# files compiled at startup and reloaded when saved. Installed at `C:\Data\local\code\WinOps`.

## Getting started

1. Run `WinOps.exe`. WinOps appears in the notification area; Windows may put its icon behind the tray's **Show hidden icons** arrow.
2. Press **Ctrl + Shift + Alt + =** to move the foreground window to the other monitor. With more than two monitors, the action cycles left-to-right, then top-to-bottom. One monitor is a no-op. Maximized windows remain maximized.
3. **Single-click** the tray icon to open **Will’s WinOps**. There is a short delay so WinOps can distinguish a double-click. **Double-click** to reload without opening the window. **Right-click** for the menu, including **Will’s WinOps**.
4. The checked **Enabled** menu item means triggers can run. Click it to switch to unchecked **Stopped**. This releases keyboard hotkeys, blocks mouse/watch triggers, and discards pending watch events. An action already executing finishes. Click **Stopped** to enable again. This choice survives a restart.
5. **Run at login** controls the current user's Startup shortcut. It is enabled in the installed copy. No administrator rights are required.

The **Actions → Run** submenu lists every loaded action, including actions without a trigger. Hover to read its description and click to run it. An ellipsis means the action asks for a path; the dialog offers the appropriate file/folder browser and remembers the selected directory. Cancel runs nothing. Manual actions respect **Stopped**. Window actions target the application window used before opening the tray menu.

The Run submenu displays configured keyboard/mouse shortcuts in an aligned column to the right of each action name. All assigned shortcuts are shown; watch-only or unbound actions have no keyboard shortcut text. These are display labels, not additional shortcut registrations.

## Tray menu and recent paths

Log dates use a readable format such as `Dec 22, 2026 2:26:09 PM`. Hover for the original timestamp/offset. The detail pane and **Copy item** retain the original timestamp and full entry.

The top-level menu is ordered **Run at login**, **Enabled/Stopped**, **Restart**, **Reload Now**, **Open**, **Actions**, **Will’s WinOps**, **Exit**. Actions contains **Templates**, **New**, **Edit**, and **Run**, in that order. Run lists actions and shows the trigger count as its final, disabled entry. While stopped, the count remains visible and action entries are disabled. Open contains Configuration, Actions folder, Log and Documentation. The Actions flyout aligns its bottom edge with the main tray menu and stays within the monitor work area.

## Will’s WinOps workspace

The workspace, menus and editors use the [Dark Owl palette](https://editorthemes.com/themes/dark-owl): a navy background, light text and blue selections. **Configuration** shows two columns, **Trigger** and **Action**, including each action's argument values. Double-click a row to edit it. Comments and blank lines remain in the file; they are not table rows. Invalid rows remain visible so they can be repaired.

The row editor has Ctrl, Shift, Alt and Win toggles and a key count of one to three. Its key boxes allow only A–Z, 0–9 and punctuation. Shifted symbols such as `{`, `}`, `:`, `"`, `<`, `>` and `?` select the corresponding physical key and enable Shift. Choices use US QWERTY key positions. Function keys, arrows, locks, whitespace and numeric-pad keys are excluded from this editor; existing text configurations using them still run and can be edited with the external editor. Mouse gestures may have zero or one held key. Manual and watch bindings retain their trigger types.

Only the chosen number of key boxes is shown. New keyboard/mouse triggers use this same editor, including argument fields, path browsing/history and live availability checks. **New action from template…** asks for a class name and full template path (or Browse), compiles its metadata to show parameter fields, and copies source only after final Create succeeds. Watch File/Folder creation keeps its dedicated path/interval/template wizard.

Under **Settings**, the sidebar order is **Preferences**, **Log**, **Configuration**, **Help**. The Log page shows **Date/Time**, **Command** and **Details**. Details is the entry's first message line; selecting a row shows only that complete entry, including multiline exception information, in a large no-wrap text box with horizontal/vertical scrolling. **Copy item** copies the full selected entry. **Refresh** reads the latest log snapshot. **Clear Log** empties the current log under the writer's lock, keeps rotated archives and allows future entries; opening the page never clears anything.

Choose the action in the same dialog. Actions declaring parameters get named fields; folder/file parameters have Browse and recent-path history. For `CopyNewFilesToRight`, these are Source and Destination. Actions without a parameter schema retain an optional comma-separated Arguments field. Save validates the prospective configuration, action, parameter paths and native hotkey availability before replacing that row. Other lines, comments and newline styles are preserved. Concurrent file edits or conflicting shortcuts reject the save without replacing the configuration.

The main window lists individual actions under **Actions**, and C# templates under **Templates → C#**. Select an action to see its description and bindings, run it, or edit its source. The heading's **+** creates an action/trigger or template; **…** provides folder/configuration operations. Configuration and Log have their own pages. **Settings → Help** opens this guide using the registered Markdown handler or preferred editor.

Run `WinOps.exe --show` to start a new WinOps instance with the workspace open. Tray/menu opens explicitly restore native visibility even when a startup shortcut or launcher requested hidden windows. A minimized workspace is restored; an off-screen workspace returns to the current monitor. Window-opening errors are logged and reported. Local health status includes the open-request count, actual native visibility and any opening error.

Actions, Templates, C# and Settings remember their expanded/collapsed state in machine-local `WinOps.workspace.json`, excluded from Git. Actions is expanded initially. At least Actions or Templates stays expanded: collapsing the last open principal branch opens the other. Closing the window hides it to the tray; **Exit** remains the explicit way to stop WinOps. Run commands share the tray's execution gate and input prompts.

File/folder input prompts and watch setup use editable recent-path dropdowns. WinOps remembers the **last 10 accepted file paths and last 10 accepted folder paths**, shared across actions, with the most recently used first. Reusing a path promotes it without duplicating it. Browse or type a path, then Run/Create to remember it; canceled dialogs and unfinished edits are not added. Switch input kind to see the corresponding file/folder history.

Press **Ctrl+Del** while a history entry is selected (or its exact value is in the text field) to remove it permanently from that history. This does **not** delete the actual file or folder. Histories and the remembered browsing directory persist in machine-local `WinOps.dialogs.json`, which is excluded from Git. Removing an entry does not change the current browsing directory.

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
| `RecordMouseClicks` | Mouse | Unbound; use Actions → Run | None; Escape stops, 60-second limit |
| `PlayMouseClicks` | Mouse | Unbound; use Actions → Run | Recorded JSON file; Escape cancels |

Folder snapshots list immediate children, sizes, and UTC modification times. File fingerprints record SHA-256, size, and deletion/recreation. Both write JSON reports in `%USERPROFILE%\Documents\WinOps\Reports` and leave source files unchanged. Automatic watch updates are quiet; manual/hotkey runs notify you when a report is ready. Use `OpenReportsFolder` to review them. Current bindings and descriptions are generated into `Actions.md` from the loaded configuration and code.

Text, configuration, and C# files open in Notepad++ when it can be found through Windows App Paths, PATH, or common installation folders; otherwise Notepad is used. Markdown opens with the registered `.md` handler. If there is no handler, WinOps tries MarkText, then the text-editor fallback. Folders open in Explorer.

Notepad/Notepad++ windows open on the monitor under the mouse when you request the file. WinOps also handles a reused editor window/tab, preserves maximization, and fits oversized windows into that monitor's working area. It waits briefly for the editor to load; a window it cannot identify or move produces a warning in the log. Other handlers keep their own placement behavior.

## Create a trigger through the tray menu

Right-click the tray icon, open **Actions → New**, and choose:

| Menu item | Information requested | What runs the action |
| --- | --- | --- |
| **Hotkey** | Modifier checkboxes, key, action | Pressing the selected combination |
| **Hotkey+Mouse** | Modifiers, optional held key, mouse button, action | Clicking that button while the selected modifiers/key are held |
| **Watch Folder** | Folder path and action | A child file/folder is created, changed, deleted, or renamed |
| **Watch File** | Full file path and action | That file changes, is replaced, is deleted, or is recreated |

Dialogs have wide, resizable path fields. Hover over a path to see it in a tooltip. File browsers remember selected directories; their initial working folder is `%USERPROFILE%\Documents\WinOps`, created if needed. Watch path text comes from its selected template (the built-in defaults are listed below). Choosing another directory or successfully creating a watch remembers that directory for browsing on future runs.

The shared shortcut editor uses modifier toggles and a chosen number of key boxes. These controls edit configuration and never send input to other applications. For a modifier-only mouse gesture choose zero keys. Legacy manually configured keys such as CapsLock or function keys still parse; F12 remains reserved by Windows. The old virtual keyboard control remains available to existing integrations but is no longer used for New keyboard/mouse triggers.

Changing a selection checks WinOps mappings, Windows global registration, live native menus, common shortcuts, and the **already collected startup UI Automation snapshot**. **White on pink** means a conflict, a likely common-shortcut conflict, or invalid input; Create is disabled. Hover over the status for the application/command or reason. Advertised bindings do not imply that a command is currently enabled.

The **common shortcut list is enabled**. Copy/paste/cut, select all, undo/redo, open/save/print/find, common tab/window commands, zoom shortcuts, and selected Windows shortcuts are rejected as **Likely in use — common shortcut** unless a detected conflict gives a more specific reason. This is a risk assessment, not a claim that WinOps discovered a live binding. For example, Ctrl+C and Ctrl+Equals are likely conflicts even when an app does not advertise them.

**Yellow on blue** says **No conflict found; application usage unverified**. UI Automation runs once per process in the background, after a 10-second startup delay, pausing 750 ms between windows and 75 ms before each control-navigation request. It walks controls incrementally rather than querying whole descendant trees in one burst. Each window has a depth, element-count and elapsed-time budget; unreachable or oversized trees leave coverage incomplete. A stuck provider can leave the worker waiting, but dialogs continue reading the current snapshot and never wait for it. The visible startup-scan status distinguishes scheduled, running, finished and incomplete coverage. Late discoveries update the selected shortcut from memory. Opening/reopening dialogs, changing keys, saving, and reloading actions never restart the scan; only a new WinOps process schedules a new pass.

The snapshot covers windows visible when that pass begins. Applications opened later, changed shortcuts and controls not reached during the pass remain unverified. UI Automation reads shortcut/name properties; it does not invoke controls or send test keystrokes. The existing WinOps/global/native-menu/common-list checks still run on selection and save. This change reduces automatic repeated interrogation; it does not establish which operation triggered NETGEAR/Bitdefender or guarantee that the product will permit the scan.

UI Automation extends detection to applications without native menus, when they expose accelerator properties. Hidden/unexposed controls, private accelerator tables, localized labels WinOps cannot parse, closed applications, and keyboard hooks cannot all be inspected. Mouse checks use the same mechanisms for an optional held keyboard shortcut; UI Automation also checks the full mouse gesture if an application advertises it. A modifier-only mouse gesture has no keyboard key to probe against global registration or the common keyboard list. The complete external mouse combination remains unverified when no exposed match is found. A global registration may succeed for Ctrl+C even when an application uses it locally; these are separate Windows mechanisms.

Choose an existing action from the dropdown, or select **New Action…**:

1. Enter a C# class/file name such as `ReviewDownloads`, without `.cs`.
2. Choose a bundled template in the editable template dropdown, type a full `.cs` template path, or use **Browse**. The defaults are Keyboard for Hotkey, Mouse for Hotkey+Mouse, WatchFolder for Watch Folder, and WatchFile for Watch File.
3. Click **Create**. WinOps validates the trigger, checks new keyboard hotkeys for conflicts, renames the template's class and constructor, compiles it, creates `Actions\ReviewDownloads.cs`, and appends the binding to `WinOps.config`.
4. The new action source opens in the editor. Implement its work and save. WinOps compiles and reloads the new version automatically.

Existing files are never overwritten by **New Action**. Compilation/validation failures leave the action and config files unchanged. You can cancel a dialog without creating anything.

### New Watch Folder / New Watch File

These dialogs start in template-copy mode: enter an action name, select or browse a template, and enter or browse the watched path. Initial template paths are exactly `%USERPROFILE%\Documents` for a folder and `%USERPROFILE%\Path\Filename.xyz` for a file. The file value is a placeholder; choose an existing real file before creating the action. Browsers continue remembering selected directories.

**Hours / minutes / seconds** load from the chosen template. WatchFolder defaults to 00:00:10; WatchFile defaults to 00:00:05. Change them before clicking Create. The copied `.cs` contains the chosen path and interval as read-only properties:

```csharp
public sealed class MyWatch : IWatchAction
{
    public string Description => "Describe the work this watch performs.";
    public ActionInputKind Input => ActionInputKind.Folder;
    public string WatchPath => @"%USERPROFILE%\Documents";
    public TimeSpan WatchInterval => new TimeSpan(0, 1, 30);
    public void Execute(ActionContext context) { /* Process context.FolderPath */ }
}
```

`IWatchAction` extends `IWinOpsAction`. Watch templates provide `WatchPath` and `WatchInterval`; FileSystem is also a compatible general-purpose watch template. Selected values replace these properties in the copied source without changing the template. Edit them later through **Actions → Edit → action** and save to reload the path/interval. These source properties are authoritative; older actions without watch settings still use paths from WinOps.config.

A positive interval checks for changes periodically and runs only when a change is detected. Polling compares existence, immediate child names/types, sizes, and modification times. Zero uses immediate filesystem events with 350 ms burst coalescing. Stopped watches discard pending changes and resume with a fresh baseline. Polling reports created/changed/deleted paths; renames appear as name/existence changes. Inputs still arrive in `context.FolderPath` or `context.FilePath`.

**Actions → Edit** lists active action source files, including files needing a compilation fix. **Actions → Templates** lists templates. Both open code using the editor preference. Template edits affect future copies; action edits affect the running action after a successful reload. Open Action Documentation has been removed; `Actions.md` is still generated and can be opened directly.

## Copy new files to the right

The ready-to-run command is [Actions/CopyNewFilesToRight.cs](Actions/CopyNewFilesToRight.cs). Its reusable template is [Templates/C#/CopyNewFilesToRight.cs](Templates/C%23/CopyNewFilesToRight.cs), available under **Templates → C#** and in the New action template chooser. It declares Source and Destination folder parameters; create a differently named action to give another copy task its own shortcut and paths.

Running the action first shows a checklist of relative paths: new files, missing folders and replacements for smaller files. Use **Select All** or **Select None**, or uncheck individual items or a folder and its contents. The checked-file count and total source bytes update with every selection; folders do not contribute to these totals. The header grows with its font. **Open Source** and **Open Destination** at the bottom right open the existing folder in Windows Explorer; opening a missing destination reports it without creating it. **Proceed** copies only approved items; **Cancel**, closing the dialog, or the fixed **30-second timeout** cancels without creating folders or writing files. The preview displays both full roots and rechecks destination sizes/links after confirmation. Files appearing after the preview are excluded. This is a preview of proposed work, not a transaction: an I/O error after Proceed may leave earlier approved copies in place.

`CopyNewFilesToRight` recursively copies Source into Destination, keeping each file's relative path. It creates missing folders (including empty folders), copies missing files, and replaces an existing destination file only if it has fewer bytes than the source. Equal-sized or larger destination files remain untouched, even when timestamps or contents differ. Destination-only files are never deleted.

For example, this manual-only binding supplies two literal folder arguments:

```ini
=CopyNewFilesToRight("C:\Source","D:\Destination")
```

A regular hotkey or a sequence of up to three keys may precede `=`. Manual runs prompt for Source and Destination with browsing and recent-folder history; the destination may be a new directory. Configured triggers use their supplied arguments without prompting. If an action has multiple distinct configured argument sets, use the corresponding trigger rather than the ambiguous Run entry.

### Multi-key shortcuts

```ini
Ctrl+Shift+Alt+1+R=CopyNewFilesToRight("C:\Source","D:\Destination")
```

Press **Ctrl+Shift+Alt+1**, release **1**, then press **Ctrl+Shift+Alt+R**. Modifiers apply to every step; they may stay held or be pressed again. The action receives its configured Source and Destination only after the complete sequence. Up to three regular keys are supported: `Ctrl+Shift+Alt+1+R+N`. Repeated keys work too: `Ctrl+Shift+Alt+1+1` requires releasing and pressing **1** again. Holding a key does not advance the sequence.

Complete each next step within **1.5 seconds**. Stop, shutdown and reload clear pending input. Shared prefixes such as `1+R` and `1+Q` are allowed. A whole shortcut cannot also be the prefix of another: `1` together with `1+R`, or `1+R` together with `1+R+N`, is rejected with the action names/configuration line. Different complete sequences can call the same action with different arguments.

Windows registrations reserve only first chords while idle. Required continuation chords are checked at load and temporarily reserved while waiting; they are released on completion, timeout or cancellation. An existing single shortcut used as a continuation runs its normal action when idle and the sequence action when expected. If another application claims a continuation later, WinOps cancels that attempt and reports the affected action. No keyboard hook or new UI Automation scan is used.

The recognizer sees registered chords, not every typed key: unrelated unregistered input does not cancel a pending sequence; its timeout still applies. A different registered chord abandons the old sequence and is processed as a fresh shortcut. In **New → Hotkey**, choose the number of keys and select each key in its box. Hotkey+mouse gestures support zero or one held regular key.

Arguments are strings, never C# expressions. Quote paths containing commas or parentheses; double a quote inside a quoted value. Backslashes stay literal. The host exposes these values as `context.Arguments`. `FolderPair` metadata requests the standard pair of folder prompts.

Source and destination must be absolute, nonoverlapping folders. Symbolic links and junctions are rejected, including links in root ancestors. IO/access failures stop that run and are reported with the action name; files already copied remain. Replacements are staged beside the destination before moving into place, so a failed transfer does not truncate the old file. Do not modify the folder trees concurrently during a copy.

## Templates and action context

### Programmer API reference

The action interface is **`WinOps.IWinOpsAction`** (the name in the code is `IWinOpsAction`, rather than `IWinAppAction`). The following contracts are defined in [Contracts.cs](src/WinOps/Contracts.cs) and supplied by `WinOps.exe`; do not copy their definitions into an action. Add `using WinOps;` and implement the interface:

```csharp
public interface IWinOpsAction
{
    string Description { get; }
    ActionCategory Category => ActionCategory.Common;
    ActionInputKind Input => ActionInputKind.None;
    void Execute(ActionContext context);
}

public interface IWatchAction : IWinOpsAction
{
    string WatchPath { get; }
    TimeSpan WatchInterval { get; }
}

public enum ActionCategory { Window, Mouse, Keyboard, FileSystem, Common }
public enum ActionInputKind { None, Folder, File, FolderOrFile, FolderPair }
public enum TriggerKind { Hotkey, HotkeyMouse, WatchFolder, WatchFile, Unbound }
```

`Description` supplies the Run tooltip and generated action documentation. `Category` describes the action; it does not restrict which APIs it may use. `Input` controls path prompts and watch compatibility. An `IWatchAction` additionally supplies the authoritative watched path and interval. Environment variables in `WatchPath` are expanded by the host. Use a whole-second interval from zero through 999:59:59; zero selects filesystem events and a positive value selects change polling. The path must exist when its watch binding loads.

The host creates and passes this context for each invocation. It is a record, so its properties are initialized with `init` or a `with` expression; actions normally read the supplied values and call its services:

```csharp
public sealed record ActionContext(nint ForegroundWindow, Action<string> Log)
{
    public TriggerKind TriggerKind { get; init; } = TriggerKind.Hotkey;
    public bool IsManual { get; init; }
    public string DataDirectory { get; init; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        "Documents", "WinOps");
    public string? FolderPath { get; init; }
    public string? FilePath { get; init; }
    public string? ChangedPath { get; init; }
    public WatcherChangeTypes? ChangeType { get; init; }
    public Action<string> Warning { get; init; } = _ => { };
    public Action<string> Error { get; init; } = _ => { };
    public Action<string> Notify { get; init; } = _ => { };
    public Action<string> CopyText { get; init; } = _ =>
        throw new InvalidOperationException("Clipboard service is unavailable in this action context.");
}
```

The defaults above matter if you construct a context yourself. During normal execution, the host supplies warning/error logging, tray notifications, and a clipboard service. Use `IsManual` to identify a Run selection: manual contexts currently retain the default `TriggerKind.Hotkey`, so `TriggerKind` alone does not distinguish a menu run. `ForegroundWindow` can be zero or refer to a window that closed after capture; validate handles before calling native APIs. Window actions should use this captured handle rather than asking for the foreground window again after the tray or an input dialog has taken focus.

`FolderPath` and `FilePath` are absolute paths supplied by watches **or** by input dialogs for manual/keyboard/mouse runs. `ChangedPath` identifies the event item, rather than necessarily the configured watch target. `ChangeType` and `ChangedPath` may be null, and watched files/folders may have disappeared before execution. For `FolderOrFile`, inspect which input property is populated. The browser's remembered directory does not change `DataDirectory`.

### A complete action example

Save the following as `Actions/DescribeSelectedFile.cs`, or create that action through New using a template, then replace its content. It can run from Run or a keyboard/mouse binding and requests a file through `Input`. A file watch can supply the same input without a dialog.

```csharp
using System;
using System.IO;
using WinOps;

public sealed class DescribeSelectedFile : IWinOpsAction
{
    public string Description => "Copy the selected file's path and size.";
    public ActionCategory Category => ActionCategory.FileSystem;
    public ActionInputKind Input => ActionInputKind.File;

    public void Execute(ActionContext context)
    {
        var path = context.FilePath
            ?? throw new InvalidOperationException("A file path is required.");
        if (!File.Exists(path))
        {
            context.Warning($"File no longer exists: {path}");
            return;
        }

        var file = new FileInfo(path);
        context.CopyText($"{file.FullName}{Environment.NewLine}{file.Length:N0} bytes");
        context.Notify("File details copied.");
    }
}
```

### Execution, dependencies, and debugging

- The public class name must match the `.cs` filename exactly, including case. It must be concrete, nongeneric, implement `IWinOpsAction`, and have a public parameterless constructor. A namespace is optional. Include your own imports; dynamically compiled sources do not inherit the host project's implicit usings.
- A **new action instance is created for every execution**. The loader also constructs an instance to read metadata when source is compiled. Keep constructors and metadata getters quick and free of side effects. Instance fields do not preserve state between invocations; use explicit files under `context.DataDirectory` if persistent state is needed. Static state can disappear when an action reloads.
- `Execute` is synchronous and runs on a thread-pool worker. WinOps permits one running action at a time and skips overlapping triggers with a warning. Keep work bounded. Do not use `async void Execute` or leave fire-and-forget tasks running: the host would consider the action finished, and later failures would escape its normal exception handling. There is currently no cancellation token or automatic execution timeout.
- Ordinary exceptions escaping `Execute` are caught by the host, logged with the action name and stack trace, and reported through the tray. Catch errors yourself when you can recover; use `context.Warning` for a recoverable condition or `context.Error` for an explicit error. Both write to `WinOps.log`. `context.Notify` is user feedback, and `context.Log` is diagnostic trace output; neither adds routine success entries to that log.
- Clipboard operations should use `context.CopyText`, which marshals to the host's UI/STA thread. An action worker has no WinForms message loop. Prefer the declarative `Input` prompt for path selection; an action needing its own interactive UI must manage an appropriate UI thread and message loop. UI Automation client work should likewise follow its threading requirements.
- Sources compile independently against the host contract and the runtime's available framework assemblies. Include private helper classes/native declarations in the same file; a neighboring `.cs` is not automatically compiled into your action. Custom NuGet dependencies and a shared-source project are not supported. The bundled actions show window, keyboard, mouse, filesystem, and `DllImport` patterns.
- Use absolute paths, `Path.Combine(context.DataDirectory, ...)` for persistent output, and explicit UTF-8 text I/O. Create required output directories. Keep generated reports outside watched folders to avoid triggering the action repeatedly. Relative paths depend on the process working directory; use `AppContext.BaseDirectory` when you specifically mean the WinOps installation folder.
- Edit through Edit and save. Reload waits for 650 ms of quiet time, compiles changed sources, validates metadata/configuration, and updates menus and `Actions.md`. Compiler errors include filenames and line numbers in `WinOps.log`. A failed reload retains the previous working version; an already-running action finishes on its original version. Double-click the tray to retry a reload after correcting a problem. Template changes only future action copies.

Useful source references: [Contracts.cs](src/WinOps/Contracts.cs), [ActionCompiler.cs](src/WinOps/ActionCompiler.cs), [ActionRunner.cs](src/WinOps/ActionRunner.cs), [MoveToOtherMonitor.cs](Actions/MoveToOtherMonitor.cs), [FolderSnapshot.cs](Actions/FolderSnapshot.cs), and [FileFingerprint.cs](Actions/FileFingerprint.cs). These links refer to source files in the project checkout. Live actions need the runtime, but do not need a project file or an installed SDK.

### Template examples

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
| `IsManual` | True when selected from the tray Run menu; manual TriggerKind defaults to Hotkey |
| `DataDirectory` | Default Documents/WinOps data/report root |
| `FolderPath` | Absolute folder path from a folder watch or a manual/hotkey/mouse input prompt; otherwise null |
| `FilePath` | Absolute full file path from a file watch or a manual/hotkey/mouse input prompt; otherwise null |
| `ChangedPath` | Full path from the last coalesced filesystem event or polling change; may be null |
| `ChangeType` | Created, Changed, Deleted, or Renamed; normally null for manual/keyboard/mouse runs; polling treats renames as name/existence changes |
| `Log(message)` | Diagnostic trace output; never writes routine output to WinOps.log |
| `Warning(message)` | Writes an explicit warning to WinOps.log |
| `Error(message)` | Writes an explicit error to WinOps.log |
| `Notify(message)` | Shows an informational tray notification without logging routine success |
| `CopyText(text)` | Copies text through the host's UI/STA thread |

Use `Encoding.UTF8` for text I/O. Templates are examples and are not active actions until copied into `Actions` and bound. Saving a template does not change actions already created from it. Sources compile independently, so each action includes its own helpers and explicit using statements. The built-in WinOps, Core and Extras assemblies are referenced automatically. Extra dependency packages and shared loose source files are not loaded automatically.

A registered Markdown handler is tried first. If Windows reports that its handler is missing or unregistered, WinOps logs a warning and retries with MarkText, then Notepad++ or Notepad. Access-denied and unrelated failures are reported without an editor retry.

## Configuration format

One binding or unbound action declaration per line. Blank lines and lines starting with `#` or `;` are ignored. These examples show the four forms; watch targets must exist before the configuration can load:

```ini
Ctrl+Shift+Alt+Equals=MoveToOtherMonitor
=CopyTimestamp
HotkeyMouse:Ctrl+Alt+MiddleClick=MouseAction
WatchFolder:%USERPROFILE%\Documents\WinOps=ReviewFolder
WatchFile:%USERPROFILE%\Documents\WinOps\example.txt=ReviewFile
```

`=CopyTimestamp` is a valid unbound action declaration. The class/file must still exist and compile; it can run from **Actions → Run** without reserving a key or starting a watch. An unbound entry is excluded from the trigger count. Actions with no configuration entry also remain available in Run.

Mouse combinations can include a held keyboard key, for example `HotkeyMouse:Ctrl+Alt+K+LeftClick=MouseAction`. This is a held combination, not a sequence. Mouse buttons are `LeftClick`, `RightClick`, `MiddleClick`, `XButton1`, and `XButton2`. The click also reaches the target application. Mouse combinations cannot be exclusively reserved. WinOps checks its own mappings, the held keyboard shortcut, and exposed application shortcut properties; unexposed external mouse use remains unverified.

Modifiers: `Ctrl`/`Control`, `Alt`, `Shift`, `Win`/`Windows`. Keyboard hotkeys require one or more modifiers and one key. Supported keys include letters, digits, `F1`–`F24` except Windows-reserved `F12`, `Numpad0`–`Numpad9`, `Equals`/`OemPlus`, `Minus`, `Space`, `Tab`, `Enter`, `Escape`, `Backspace`, `Delete`, `Insert`, `Home`, `End`, `PageUp`, `PageDown`, arrows, `Comma`, `Period`, `Slash`, `Backslash`, `Semicolon`, `Quote`, `Backtick`, `LeftBracket`, `RightBracket`, `CapsLock`, `NumLock`, `ScrollLock`, `PrintScreen`, and `Pause`. Lock keys are regular keys: use `Ctrl+CapsLock`, not `CapsLock+C`.

`Equals` is the main keyboard `=/+` virtual key; punctuation follows the keyboard layout. A literal equals also works: `Ctrl+Shift+Alt+==MoveToOtherMonitor`. The last equals separates the action. Action names are case-sensitive and must match the class and `.cs` filename. Duplicate normalized triggers are rejected.

## Reloading, watches, and errors

`Actions\Disabled` is an archive: all files there, including nested files, are excluded from action compilation, menus, documentation, and execution. Bindings for archived `.cs` filenames stay in `WinOps.config` but are inactive and do not reserve keys or create watches. Even invalid C# in Disabled is harmless. Move an action back directly into `Actions` to compile and restore its bindings; normal validation and hotkey-conflict checks still apply. An active source with the same filename takes precedence over an archived copy. Unknown action names that are not archived still produce errors.

Moving files into/out of Disabled reloads the active configuration automatically. Editing an archived file's contents does not reload it. `CenterMouseOnWindow.cs` has been moved there, so its keyboard and mouse triggers are currently inactive.

Archiving an action releases its triggers even if another action has a compilation error. An invocation already executing can finish; archived actions cannot be started again. Other working actions retain their last valid versions if the rest of the reload fails.

Saving `WinOps.config` or a top-level `Actions\*.cs` file reloads after 650 ms of quiet time. Create/delete/rename and editor replacement saves are supported. Only changed source files are recompiled. A rejected reload retains the previous complete working configuration. Startup errors leave WinOps in the tray so saving a correction can repair it.

Watches cover immediate children, without recursive subfolder monitoring. Zero-interval event watches coalesce bursts for 350 ms; positive-interval watches periodically compare metadata snapshots. A folder action should scan its folder when it needs every change in a burst. File watches support editor replacement and deletion/recreation. Polling continues checking for a removed path to reappear; event-watcher errors are logged and may require restoring the path and reloading. Host-generated logs, state/status/preferences, and Actions.md are excluded to avoid self-trigger loops.

Actions run on a worker thread, one at a time. A trigger arriving while another action runs is skipped with a warning. Action exceptions are logged, a notification appears, and later actions can still run. A source reload does not interrupt an action already running. WinForms UI work inside an action needs its own UI thread.

`WinOps.log` contains **startup, shutdown, warnings, and errors only**. Successful reloads, normal executions, editor opens, and ordinary toggles are silent. Full exception and compiler details go in the log. Configuration errors include the source line and action name when recoverable; load/compile errors identify the action source, and execution errors name the running action. Clicking an error notification opens WinOps.log in the preferred editor, waits for its file window, then sends Ctrl+End to move to the end. Informational notifications do not use this log shortcut. It rotates at 2 MiB, keeping three prior logs. `WinOps.state.json`, `WinOps.dialogs.json`, and `WinOps.status.json` hold local toggle state, the remembered directory, and the current runtime status; these and logs are excluded from Git.

`Actions.md` is regenerated after a successful reload and lists actions, descriptions, triggers, source watch paths, and intervals. The tray's **Open → Documentation** command opens this guide; the removed Open Action Documentation command is no longer shown.

Actions are trusted local C# code, not sandboxed scripts. Ordinary exception handling cannot contain process termination, stack overflow, native corruption, or a permanently blocked action. The move action may be unable to move elevated applications. A synced action source folder propagates executable code changes between machines.

## Build, test, and update

Requires Windows and the .NET 11 SDK to build. The published x64 app requires the .NET 11 Windows Desktop Runtime. Roslyn is included; the SDK is not required for live action compilation.

The pure logic library and unit suite also build and run on Linux; neither references the Windows app.

```powershell
# Real unit tests: no hooks, UI Automation, dynamic compilation, filesystem I/O or helper processes.
dotnet run --project tests/WinOps.UnitTests/WinOps.UnitTests.csproj -c Release
# Conservative local checks; no test/app binaries or action code are executed.
.\Tools\Verify-Local.ps1 -RequireRunning
# Optional production-only compilation (writes bin/obj, does not launch the app).
.\Tools\Verify-Local.ps1 -Build -RequireRunning
# Exit the tray app before publishing; existing config/actions are preserved.
.\Publish.ps1
```

`src/WinOps.Core` contains the production parser, mouse matching, binding conflict rules, advertised-shortcut text matching, common shortcut risks, recent-path ordering, documentation rendering, editor-selection policy, execution gate, and rectangle math. The host calls these same implementations; the tests do not copy them. Injected keyboard-state/application-lookup functions supply test data without accessing Windows. Path operations manipulate strings without opening files.

`tests/WinOps.UnitTests` is a package-free assertion runner with a nonzero exit code on failure. It references only Core and uses the standard .NET runtime, without a test-host child process. Architecture assertions reject app/desktop/compiler/process-launch references and native imports. GitHub runs it on Windows and Linux. `WinOps.Core.dll` and `WinOps.Extras.dll` ship beside the host and is shared with dynamically compiled actions.

See [verification guidance](tests/VERIFICATION.md) for what each check establishes. The existing integration runner and smoke script remain **CI-only on this NETGEAR-protected computer**. Even the runner's default mode uses helper processes, dynamic action execution, global registrations and UI Automation. Omitting UI/desktop flags is not sufficient to isolate pure logic. The separate integration suite continues running in GitHub's Windows CI, with rendered dialog images available for inspection.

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

The runtime health file also includes `StartupScanCompleted`, `StartupScanStatus` and `StartupScanEntryCount`. Completed means the one-shot scan worker has finished; check its status text for incomplete coverage or provider failures. It does not prove that every application shortcut was discoverable. Scan progress updates this file without routine success logging.
