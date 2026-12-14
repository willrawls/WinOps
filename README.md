# WinOps

A .NET 11 Windows tray utility for configurable global hotkeys and C# actions. Installed at `C:\Data\sync\WinOps`.

## Use

Run `WinOps.exe`. The default binding moves the foreground window to the next monitor:

```ini
Ctrl+Shift+Alt+Equals=MoveToOtherMonitor
```

With two monitors this switches between them. With more monitors, it cycles left-to-right, then top-to-bottom. One monitor is a no-op. The action preserves maximized state, maps the normal window position into the destination working area, scales its size for the destination DPI, and clamps it to fit.

WinOps is installed to run at the current user's sign-in through a Startup shortcut. The tray's **Run at sign-in** item toggles this. No administrator privileges are required. Startup here means user sign-in, when the desktop exists.

The tray offers configuration, actions, log, manual reload, restart, and exit. Double-click the icon to open the log. A second instance is rejected.

`Actions.md` beside the executable documents the loaded actions and their current bindings. WinOps regenerates it after each successful reload. Its table includes hotkey, hotkey + mouse, folder-watch, and file-watch columns. This initial version implements keyboard hotkeys; the other trigger types are reserved for later work.

## Configuration and live reload

`WinOps.config` contains one `Hotkey=ActionName` per line. Blank lines and lines beginning with `#` or `;` are ignored. Whitespace around tokens is ignored. Action names are case-sensitive and must match a public class and the `.cs` filename in `Actions`.

Supported modifiers: `Ctrl`/`Control`, `Alt`, `Shift`, `Win`/`Windows`. Specify one or more modifiers followed by exactly one key. Key names include letters, digits, `F1`–`F24` (except reserved `F12`), `Numpad0`–`Numpad9`, `Equals`/`OemPlus`, `Minus`, `Space`, `Tab`, `Enter`, `Escape`, `Backspace`, `Delete`, `Insert`, `Home`, `End`, `PageUp`, `PageDown`, arrows, `Comma`, `Period`, `Slash`, `Backslash`, `Semicolon`, `Quote`, `Backtick`, `LeftBracket`, and `RightBracket`.

`Equals` identifies the main keyboard `=/+` virtual key (OEM_PLUS); it is not numpad Add. The default requires Ctrl, Shift, and Alt. A literal `=` is also accepted: `Ctrl+Shift+Alt+==MoveToOtherMonitor` (the last equals separates the action). Punctuation follows the Windows keyboard layout. Windows-reserved shortcuts may be unavailable; WinOps reports registration failures and Windows error codes. Duplicate normalized bindings are rejected.

Saving `WinOps.config` or a top-level `Actions\*.cs` file triggers a reload after 650 ms of quiet time. Create, delete, rename, and editor replace-on-save operations are handled. Only changed action sources are recompiled. New assemblies load into collectible contexts, so old versions can be reclaimed after active executions finish.

Reloads are transactional: validation, compilation, contract checking, and registration of new hotkeys must all succeed before the active snapshot changes. On any error the previous working actions and bindings stay active. Startup errors leave the tray running with no active hotkeys; fixing and saving the files automatically retries. Compiler errors include source filenames and line/column numbers in `WinOps.log`. On startup an error dialog also appears; subsequent reload errors use tray notifications.

All `.cs` files in `Actions` are validated, including unbound actions. Sources compile independently; shared helper source files and extra assembly dependencies are not supported in this initial version. Edit and test actions on the same machine running WinOps; a sync folder can propagate executable code changes between machines.

## Add an action

Copy one of the ready-to-compile files from `Templates` into `Actions`, rename the file and its public class, and add a binding:

| Template | Example operation |
| --- | --- |
| `Templates/Mouse.cs` | Reads cursor coordinates |
| `Templates/Keyboard.cs` | Reads Shift-key state |
| `Templates/FileSystem.cs` | Lists files beside WinOps.exe |
| `Templates/Common.cs` | Combines mouse, keyboard, and file-system reads |

Every template includes common imports for Windows Forms/window and cursor types, native API calls, geometry, file I/O, collections, LINQ, text/JSON, diagnostics, and threading/tasks. `MoveToOtherMonitor.cs` starts with the Mouse template's imports. Templates are examples, not automatically registered actions, and editing a template does not reload actions derived from it.

Create `Actions\Example.cs`:

```csharp
using WinOps;

public sealed class Example : IWinOpsAction
{
    public void Execute(ActionContext context)
    {
        // Captured at hotkey receipt, before the action is queued.
        var window = context.ForegroundWindow;
        context.Log($"Foreground window: 0x{window:X}");
    }
}
```

Add a binding such as `Ctrl+Alt+E=Example`. A public parameterless constructor is required. Each invocation gets a new action instance. Sources need explicit `using` directives; project implicit usings do not apply to dynamically compiled files.

Actions run on a worker thread and should complete promptly. Only one action executes at a time; presses received while an action runs are skipped and logged. Thrown exceptions are logged, a tray notification is shown, and later hotkeys continue working. An action already executing finishes using its old version even if its source reloads. WinForms UI work inside custom actions must arrange its own UI thread.

These are trusted local C# programs, not sandboxed scripts. Process termination, stack overflow, native memory corruption, or a permanently blocked action cannot be contained with ordinary exception handling. A window owned by an elevated application may reject moves from normal WinOps. Never elevate just to load an untrusted action.

## Logs

`WinOps.log` is written beside the executable with timestamps and full exception details. It rotates at 2 MiB, keeping three prior logs. That folder must be writable. Logs, binaries, and build outputs are excluded from Git.

## Build, test, and publish

Requires Windows and the .NET 11 SDK to build. Published output requires the .NET 11 Windows Desktop Runtime; Roslyn is included, so action reloads do not require the SDK.

```powershell
dotnet build .\src\WinOps\WinOps.csproj -c Release
dotnet run --project .\tests\WinOps.Tests\WinOps.Tests.csproj -c Release
# Optional: moves only a dedicated test window on your desktop.
dotnet run --project .\tests\WinOps.Tests\WinOps.Tests.csproj -c Release -- --desktop
# Exit the running WinOps tray app first.
.\Publish.ps1
# Isolated published-host test: broken/fixed saves, atomic replacement, bindings,
# documentation, and action exceptions. Run with the installed tray app exited.
.\tests\Smoke.ps1
```

Publishing preserves existing config/actions and copies the runtime files beside this README. The executable, config, and Actions directory must travel together. Deployment currently targets Windows x64.

For command-line validation, use `Start-Process -Wait -PassThru` because WinOps is a GUI executable:

```powershell
$result = Start-Process .\WinOps.exe -ArgumentList '--validate' -Wait -PassThru
$result.ExitCode # 0 = valid, 1 = error; see WinOps.log
# Also verifies hotkey availability. Exit the running tray app first.
Start-Process .\WinOps.exe -ArgumentList '--check-hotkeys' -Wait -PassThru
Start-Process .\WinOps.exe -ArgumentList '--install-startup' -Wait
Start-Process .\WinOps.exe -ArgumentList '--uninstall-startup' -Wait
```

The test harness covers configuration validation, dynamic compilation and diagnostics, action exception isolation and serialization, reload rollback, DPI/window geometry, and actual Windows hotkey registration conflicts/rollback. `--desktop` additionally exercises normal and maximized movement using a disposable test window; results depend on the monitors connected to the session.

## Windows API references

- [RegisterHotKey](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-registerhotkey)
- [WINDOWPLACEMENT and workspace coordinates](https://learn.microsoft.com/en-us/windows/win32/api/winuser/ns-winuser-windowplacement) (the installed Windows SDK header defines the native Windows layout; `rcDevice` is Mac-only)
