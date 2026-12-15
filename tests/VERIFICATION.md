# WinOps verification on a NETGEAR-protected computer

## What we have observed

NETGEAR blocked `WinOps.Tests.exe` and later blocked the production app while its former automatic scan was being invoked. The detection message did not identify an exact API or test assertion. The current paced startup scan has completed on this computer, with the app still running and no new warnings/errors in WinOps.log. That is useful evidence, not a guarantee of future antivirus decisions.

Bitdefender's [Advanced Threat Defense documentation](https://www.bitdefender.com/consumer/support/answer/2024/) describes behavior-based scoring across processes. We cannot certify that a particular test will never trigger it or infer that slower execution alone resolved the original detection.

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
| Installed/published hashes | The five primary installed runtime files match the latest local publish output | That the app cannot be flagged by antivirus |
| Preferences data inspection | Any existing recent-path arrays meet their size, path and uniqueness invariants | MRU ordering/deletion behavior; those are tested in CI |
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

The parser, history ordering, documentation rendering and rectangle-mapping assertions are algorithmic, but they currently share the same flagged runner with the native scenarios. Their implementation is validated in CI. We will not retry that quarantined executable, rename it, invoke it indirectly, or disable protection to run selected methods locally. A future clean separation would require genuine dependency boundaries and a reviewed local execution policy, rather than changing filenames.

The current Windows CI workflow runs the behavioral checks and publishes PNG dialog previews. No local check above substitutes for those tests or proves that an antivirus detection was a false positive.
