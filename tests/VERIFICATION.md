# WinOps verification on a NETGEAR-protected computer

## What we have observed

NETGEAR blocked `WinOps.Tests.exe` and later blocked the production app while its former automatic scan was being invoked. The detection message did not identify an exact API or test assertion. An earlier paced startup scan completed on this computer with the app still running and no new warnings/errors in WinOps.log. The later Core/menu launch was incorrectly reported as having exited: the restricted tool context could not observe the desktop process and read stale status. Verification from the normal desktop context confirmed the same PID still running after the one-shot scan completed (nine bindings, nine advertised shortcut entries, incomplete coverage). An unobservable PID alone does not establish a crash or antivirus termination.

Bitdefender's [Advanced Threat Defense documentation](https://www.bitdefender.com/consumer/support/answer/2024/) describes behavior-based scoring across processes. We cannot certify that a particular test will never trigger it or infer that slower execution alone resolved the original detection.

## Local pure unit tests

Configuration-table projection and row replacement (including LF/CRLF, comments, malformed rows and stale data), the restricted key whitelist and shifted-punctuation mapping are tested in Core. Actual Dark Owl rendering, double-click/modal editing, parameter collection, concurrent-save rejection and validation rollback are Windows CI integration checks. CI publishes configuration-table/editor screenshots; none of these GUI tests run locally.

Log grouping, multiline preservation, duplicate timestamps and malformed/orphan text are also pure tests. CI verifies the shared New/Edit control, visible key-box counts, template preparation/final creation, Settings navigation order, log-row selection, full-entry copying through an injected clipboard and explicit Clear Log on isolated fixture files. The real user's log is never cleared by tests or installation.

```powershell
dotnet run --project tests/WinOps.UnitTests/WinOps.UnitTests.csproj -c Release
```

Sequence validation/JSON/timing/coordinate transforms and effect-injected playback ordering/cancellation also run in Core. The unit project explicitly rejects a reference to the native WinOps.Extras assembly. It never records or replays desktop clicks.

Recursive-copy tests use an in-memory `ICopyFileSystem`, exercising relative traversal, size comparisons, directory creation, repeat runs, overlapping-root rejection and link/collision failures without disk writes. Action-call parsing/quoting and configuration round trips run locally too. Actual filesystem copying, the compiled action and folder prompts remain Windows CI integration checks.

Sidebar preference defaults, JSON restoration, normalization and expansion transitions are pure Core tests. Actual workspace persistence, Help routing through an injected opener, tray-click behavior, close-to-tray and screenshots are checked only by the Windows CI runner.

The Windows runner also launches a dedicated workspace helper with hidden STARTUPINFO. It checks native visibility rather than only WinForms `Visible`, including recovery from a native hide, a minimized window and off-screen bounds. The helper is CI-only and is never launched by local verification.

Workspace popup checks dismiss the menu through the WinForms message filter and reopen it. Popup menus are reused while the workspace lives; they must not be disposed synchronously from their `Closed` event, because WinForms still accesses the menu during click cleanup.

Multi-key shortcut parsing, prefix conflicts, one/two/three-key matching, repeated keys, ignored repeat events, shared-prefix branching, exact modifier matching, timeout/reset and configured argument delivery run in the pure suite. Windows CI verifies first-chord/shared-prefix registrations, temporary continuation release, conflict rollback, late registration failures, native no-repeat behavior and end-to-end sequence dispatch into the copy action. These native tests are never run on the protected local desktop.

Unbound declarations, action/line diagnostic formatting, exception unwrapping and error-notification routing have local pure tests too. Tray notification-click wiring and native Ctrl+End delivery to a dedicated editor control run only in Windows CI.

These are behavioral assertions against the same implementation used by the app, not syntax or health checks. The suite covers parser validation and round trips, exact mouse matching, binding conflicts, common-shortcut risk data, advertised-shortcut text, immutable recent-path ordering/removal/capacity, documentation content, editor lookup precedence, execution epochs, and monitor rectangle math.

`WinOps.UnitTests` references only `WinOps.Core` (`net11.0`). Core has no Windows host, WinForms/WPF/UI Automation, Roslyn, native imports, filesystem watcher, or process-launch dependencies. Test keyboard-state/editor lookups use in-memory delegates. Paths are hypothetical strings: the tests do not read/write files, scan applications, reserve keys, install hooks, compile actions, invoke helpers or launch editors. The package-free runner executes all assertions in its own process and returns nonzero on failure; it does not use a separate test-host process. Architecture assertions check the assembly reference boundary and prohibit native imports in Core. Review those guards when extending the suite.

The suite runs on Windows and Linux in CI. The separate Windows integration executable is not needed to build or run it. A successful local run is evidence for these rules, not a guarantee about future NETGEAR decisions or native Windows behavior.

## Conservative local checks

From the project root:

```powershell
.\Tools\Verify-Local.ps1 -RequireRunning
# Explicit opt-in: compile only production code, without launching it or running tests.
.\Tools\Verify-Local.ps1 -Build -RequireRunning
```

Without `-RequireRunning`, the script can inspect available files without starting the app. The default checks are read-only; `-Build` additionally writes normal SDK build output under bin/obj and requires an installed SDK and previously restored packages.

| Check | What it establishes | What it does not establish |
| --- | --- | --- |
| Project XML / manifest JSON parsing | Files can be read and parsed by their real parsers | Correct application behavior |
| PowerShell syntax parsing | Scripts have valid syntax without executing their contents | That every script branch succeeds |
| Installed/published hashes | The primary installed runtime files, including Core and Extras, match the latest local publish output | That the app cannot be flagged by antivirus |
| Preferences data inspection | Any existing recent-path arrays meet their size, path and uniqueness invariants | Persistence/GUI behavior; ordering/deletion rules have separate local unit tests |
| Live PID/path and health JSON | The installed process is alive; its reload and one-shot scan status are visible | That every application's private shortcuts were discoverable |
| Log inspection | Warning/error counts since the latest startup | NETGEAR's own event history |
| Git whitespace inspection | The current source diff has no whitespace errors | Functional correctness |
| Optional production-only build | The real production C# project compiles | Runtime action compilation, input hooks or GUI behavior |
| Reviewing CI-rendered PNGs | Actual test-rendered keyboard/dialog layout can be inspected locally | Perfect equivalence across every Windows theme/DPI setting |

These checks have been used here without an observed process interruption. The script does not load WinOps assemblies, execute action code, launch test/app binaries, create helper windows, register global keys/hooks, send input, inspect other applications' UI, or change security settings. It does read this app's PID metadata and installed files. It does not print remembered file/folder values.

## Tests kept in Windows CI

The existing `WinOps.Tests.exe` is not a pure unit-test executable, even with no command-line flags. Its [entry point](WinOps.Tests/Program.cs) invokes dynamic action compilation/execution, native hotkey registration, and UI Automation tests that launch helper processes. The editor/native-menu checks also launch a helper. `--ui` adds GUI scenarios; `--desktop` adds native input/hook and window-operation checks. The isolated smoke script launches a real app and dynamically compiled actions.

Keep the following in CI while the local detection remains unresolved:

- The entire existing test executable, including its default mode. Merely omitting `--ui`/`--desktop` does not remove all native/process activity.
- Dynamic compilation/reload and action-execution tests, including template compilation and constructor/metadata validation.
- Hotkey reservation/conflict checks, mouse hooks, input injection, real window movement and clipboard GUI scenarios.
- Desktop-wide UI Automation/native-menu discovery and test helper processes or editor launches.
- `tests/Smoke.ps1` and app CLI validation used as test automation. `--validate` compiles/constructs actions; `--check-hotkeys` also constructs trigger sources. Neither is a read-only configuration-parser check.

The former algorithmic checks have moved out of the Windows runner into the independent Core unit suite. Integration checks still exercise boundaries such as persisted history, documentation writes, dynamic action compilation with the shared Core assembly, and actual native registrations. We will not retry the quarantined integration executable, rename it, invoke it indirectly, or disable protection to run selected methods locally.

The Windows CI command includes `--extras-desktop`: its dedicated window receives synthetic test clicks, captures them with the explicit recorder, and verifies playback delivery. It also checks capture timeout/cancellation, file round trips and shared helpers. None of these native scenarios run locally.

The current Windows CI workflow runs the behavioral checks and publishes PNG dialog previews. No local check above substitutes for those tests or proves that an antivirus detection was a false positive.
