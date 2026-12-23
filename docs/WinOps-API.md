# Programming WinOps.dll

## TL;DR

Implement `IWinOpsAction` in one public class matching its `.cs` filename. Put the file directly in `Actions`. Use `ActionContext` for input paths, the captured foreground window, clipboard, notifications, logging, and the Reports directory. Save to compile/reload. Use [WinOps.Extras](WinOps-Extras.md) for explicit mouse recording/playback.

[Back to the user guide](../README.md) · [Extras API](WinOps-Extras.md) · [Action refactoring audit](Action-Refactoring.md)

## What the assemblies provide

| Assembly | Purpose | Dependencies/effects |
| --- | --- | --- |
| `WinOps.dll` | Windows tray host, action contracts/context, window queries, file opening, compiler/reload/watch services | Windows desktop runtime; operations run when called |
| `WinOps.Core.dll` | Metadata, binding parsing/matching, geometry, history rules, documentation, sequence data/timing | Plain .NET 11; no hooks, native imports, UI Automation or helper processes |
| `WinOps.Extras.dll` | Explicit mouse capture, replay, cursor operations, sequence file persistence | Windows desktop runtime + Core; never records or replays just by loading |

`WinOps.dll` is the executable host's managed assembly, rather than a general-purpose cross-platform package. An external Windows C# project can reference the DLLs, but should not construct `TrayApplication` merely to use a helper. When using the action folder, the host supplies references automatically and shares these assemblies across collectible action load contexts.

## Minimal action contract

```csharp
using WinOps;

public sealed class ShowWindowDetails : IWinOpsAction
{
    public string Description => "Copy the current window's title and bounds.";
    public ActionCategory Category => ActionCategory.Window;
    public void Execute(ActionContext context)
    {
        var window = WindowTools.RequireApplicationWindow(context.ForegroundWindow);
        context.CopyText($"{WindowTools.GetTitle(window)}: {WindowTools.GetBounds(window)}");
    }
}
```

An optional configuration line `=ShowWindowDetails` declares the action without a trigger; it must still exist/compile. Unbound declarations never reserve a key or create a watch.

Keyboard bindings also accept up to three regular keys after shared modifiers, such as `Ctrl+Shift+Alt+1+R=CopyNewFilesToRight("C:\Source","D:\Destination")`. The final chord dispatches the normal action with `context.Arguments`; intermediate keys never invoke it. `Binding.Keys` exposes normalized chords, while `Binding.Hotkey` remains the first chord for compatibility. `HotkeySequenceMatcher` contains the pure recognition rules in Core; `HotkeyWindow` owns native registrations. See [sequence rules](../README.md#multi-key-shortcuts).

Save as `Actions/ShowWindowDetails.cs`, then run it from **Actions → Run**, or bind it in configuration. Constructors and metadata getters must be side-effect free: they run during compilation/validation. There must be a public parameterless constructor. Each invocation constructs a fresh action instance; instance fields do not persist across runs.

| Member | Required/default | Meaning |
| --- | --- | --- |
| `string Description { get; }` | Required; public, nonempty, no public setter | Tooltip and generated action documentation |
| `ActionCategory Category { get; }` | Common | Window, Mouse, Keyboard, FileSystem or Common; descriptive metadata |
| `ActionInputKind Input { get; }` | None | None, Folder, File, FolderOrFile or FolderPair; FolderPair supplies two paths in Arguments |
| `IReadOnlyList<ActionParameter> Parameters { get; }` | Empty | Positional parameter schema for the configuration row editor; defaults preserve older actions |
| `void Execute(ActionContext context)` | Required | Synchronous operation on the serialized worker |

Do not use `async void Execute`. To keep exceptions inside the host's boundary, finish finite asynchronous work with `.GetAwaiter().GetResult()` before returning. There is one action at a time; further triggers while busy are skipped with a warning. Normal exceptions are logged and reported without disabling later actions. Messages distinguish loading/configuration from execution and identify the action. Calling context.Error also logs the named action and displays an error notification; clicking it opens the log at the end. Process termination, native corruption, stack overflow and indefinitely blocked work cannot be contained by this boundary.

## ActionContext reference

An action can declare its configuration arguments without opening its own dialogs:

```csharp
public IReadOnlyList<ActionParameter> Parameters => new ActionParameter[]
{
    new("Source", ActionInputKind.Folder, MustExist: true),
    new("Destination", ActionInputKind.Folder),
    new("Label", DefaultValue: "Backup")
};
```

Include `using System.Collections.Generic;` in the action. `ActionParameter(Name, Input = None, MustExist = false, DefaultValue = null)` describes one required string argument. Supported inputs are None (text), Folder and File. Names must be unique and nonempty; declarations and getters must be side-effect free. Values retain declaration order in `context.Arguments`. File/folder values must be absolute or expand from environment variables; `MustExist` is checked when saving an edited binding. Missing destination folders are allowed when `MustExist` is false. Unschematized actions keep their existing literal arguments. No action is executed by the editor.

| Member | Use |
| --- | --- |
| `nint ForegroundWindow` | Handle captured at dispatch; a tray run uses the previous application window |
| `TriggerKind TriggerKind` | Hotkey, HotkeyMouse, WatchFolder or WatchFile |
| `bool IsManual` | True for tray runs; check this first because manual TriggerKind defaults to Hotkey |
| `string DataDirectory` | Default `%USERPROFILE%\Documents\WinOps` root for action data |
| `string? FolderPath` / `FilePath` | Absolute configured or prompted input; can disappear before Execute |
| `IReadOnlyList<string> Arguments` | Literal strings from `ActionName(arg1,arg2)` in configuration. `ActionInputKind.FolderPair` prompts for Source/Destination on manual runs and supplies them here. |
| `string? ChangedPath` | Last coalesced filesystem/polling event path; may be a child of the watched folder |
| `WatcherChangeTypes? ChangeType` | Created/Changed/Deleted/Renamed; normally null for manual/input runs |
| `Log(string)` | Diagnostic trace only; routine output does not enter WinOps.log |
| `Warning(string)` / `Error(string)` | Explicit persistent warning/error entries |
| `Notify(string)` | Informational tray notification, marshaled by the host; routine success is not logged |
| `ReviewCopy(CopyPreview)` | Shows the copy checklist on the host UI thread; returns approved relative paths, or null on Cancel/close/30-second timeout. Default returns null. |
| `CopyText(string)` | Clipboard through the host STA dispatcher; prefer this to direct clipboard calls |
| `string EnsureReportsDirectory()` | Explicitly create/return `<DataDirectory>/Reports`; idempotent |

Delegates on a manually constructed context are mostly no-ops; `CopyText` throws until a clipboard service is provided. The normal host populates real services. The host does not provide an action-wide cancellation token: long-running operations must expose their own finite limit/cancellation, as the Extras APIs do.

```csharp
var output = Path.Combine(context.EnsureReportsDirectory(), "report.txt");
File.WriteAllText(output, "Hello", new UTF8Encoding(false));
context.Notify("Saved: " + output);
```

## Shared window helpers

`WindowTools` removes repeated native declarations from actions:

| Method | Result/behavior |
| --- | --- |
| `IsApplicationWindow(nint)` | True for an existing window other than the desktop/shell window |
| `RequireApplicationWindow(nint)` | Return the handle, or throw `InvalidOperationException` |
| `GetBounds(nint)` | Screen-coordinate `System.Drawing.Rectangle`, including negative coordinates |
| `GetTitle(nint)` | Window caption (can be blank; up to 4095 characters) |
| `GetProcessId(nint)` | Owning process ID |

Queries race window closure. Catch ordinary exceptions when closure should be a no-op; otherwise let the host report them. These helpers do not elevate permissions or move/focus windows. `MoveToOtherMonitor` retains its specialized DPI/maximized-state implementation in its action file.

`WindowGeometry.MapToMonitor`, `FitInWorkArea`, and `BottomAlignedFlyout` are pure rectangle helpers in Core. Geometry uses physical desktop pixels, not normalized mouse input or WPF logical units.

## Watch actions

`IWatchAction : IWinOpsAction` adds `string WatchPath { get; }` and `TimeSpan WatchInterval { get; }`. Environment variables in WatchPath expand in the host. The path must be absolute after expansion; watch registration validates existence. Source properties override the watch binding's path/interval.

Zero interval uses change events; a positive whole-second interval polls for **changes**, not unconditional scheduled execution. Maximum interval is 999:59:59. Watches cover immediate children and coalesce events; scan the folder when the action needs every changed item. A watched file's deletion is a valid event, so do not assume FilePath exists during Execute. Write generated output away from watched sources to avoid loops.

## File opening and input UI

`FileOpener.OpenAtEnd(path, warningCallback)` opens a text file and, after finding its Notepad/Notepad++ window, requests foreground focus and sends Ctrl+End. The existing Open method does not navigate. If the editor cannot be identified/focused, or the user is holding a modifier, navigation is skipped with a warning. Error-notification clicks use OpenAtEnd for WinOps.log.

`FileOpener.Open(path, warningCallback)` opens an existing file/folder using the desktop policy. Markdown uses its association first, then falls back to MarkText/Notepad++/Notepad when Windows reports a missing/unregistered handler. Other text/code uses Notepad++ when available. Notepad-family windows are placed on the mouse's monitor. Access-denied failures propagate; they are not retried as association failures.

The host's path dialogs remember ten file and ten folder values. Ctrl+Del removes a remembered value only. Prefer declaring `Input` to constructing custom dialogs in an action: Execute is a worker thread, not the tray's STA UI loop.

## Core types useful to programmers

- `Hotkey.Parse`, `MouseGesture.Parse`, `Configuration.Parse`: normalized declarations and validation, without reserving native shortcuts.
- `Binding` (`HasTrigger` and config `SourceLine`), `TriggerKind` (including `Unbound`), `ActionMetadata`, `ActionInputKind`, `ActionCategory`, `WatchSettings`: shared data.
- `BindingConflicts.Overlap`, `ShortcutText.MatchesBinding`, `CommonShortcuts.Find`: structural/text/risk rules. They do not prove a key is unused by Windows or another app.
- `RecentPathHistory`: immutable MRU ordering/removal/capacity; persistence belongs to the desktop adapter.
- `ExecutionGate`: epoch-based invalidation across Enabled/Stopped transitions.
- `ActionDocumentationRenderer`: render Markdown from metadata/bindings without filesystem I/O.
- `WinOps.Extras.MouseSequence`, `MouseSequenceBuilder`, `MouseSequencePlayer`, `MouseTiming`: pure sequence data and effect-injected playback engine; see [Extras](WinOps-Extras.md).

`ActionCompiler`/`PreparedReload`, `TriggerSources`, `HotkeyWindow`, `KeyAvailability`, `AutomationShortcuts` and `TrayApplication` are host machinery. Although some are public, invoking them may compile/run actions, reserve keys, install hooks, read UI Automation, or start watches. They are not needed by ordinary action code and are excluded from local pure unit tests.

## References and deployment

For another Windows project, target `net11.0-windows`, enable WinForms if using desktop types, and add references to the installed WinOps.dll, WinOps.Core.dll, and optionally WinOps.Extras.dll. Keep the three files from the same publish together. Dynamic action compilation already references them; arbitrary NuGet packages and shared loose source files are not loaded automatically.

Actions are trusted local executable C#, not sandboxed scripts. A source save compiles before committing the new action; errors retain its previous working version. Files under `Actions/Disabled` are ignored. Templates affect future copies only. Normal native integration/capture/playback tests remain CI-only on this computer; the [pure suite](../tests/VERIFICATION.md) references only Core.

### Reviewed recursive copies

`RecursiveCopy.Run(source, destination, files, review)` enumerates without writes, passes a `CopyPreview` (full roots and relative `CopyPreviewItem` records, including each file's source `SizeBytes`) to the reviewer, then copies approved items only. Returning null or no selections performs no writes. An unchecked missing folder excludes its descendants. Destination sizes and link ancestry are rechecked after approval; files appearing after the preview are excluded. Omitting `review` is the explicit noninteractive library API; the shipped action and template always pass `context.ReviewCopy`. The 30-second deadline begins when the checklist opens, after enumeration. I/O failures after Proceed may leave earlier completed copies; this is not a rollback transaction.

`CopySelectionTotals.From(selectedItems)` returns the file count and total source bytes for a checked subset; directories are excluded. Sizes are snapshots from preview enumeration and may change before a confirmed copy.
