# Action code audit

[WinOps.dll API](WinOps-API.md) · [User guide](../README.md)

The audit examined seven active action files and the archived CenterMouseOnWindow example before adding the two Extras examples. Files in Disabled were read as source only; none were activated or modified.

| Common operation | Original callers | Decision |
| --- | --- | --- |
| Create `<DataDirectory>/Reports` | FileFingerprint, FolderSnapshot, OpenReportsFolder (3 active) | Extracted `ActionContext.EnsureReportsDirectory()` into WinOps.dll; all three call it |
| Validate a captured foreground-window handle | CopyWindowSummary, MoveToOtherMonitor, ToggleAlwaysOnTop (3 active) | Extracted `WindowTools.IsApplicationWindow/RequireApplicationWindow`; all three use the shared checks |
| Query native window bounds/RECT declarations | CopyWindowSummary, MoveToOtherMonitor, archived CenterMouseOnWindow | Active callers use `WindowTools.GetBounds`; archived source remains untouched |
| Stable path-derived SHA-256 report names | FileFingerprint, FolderSnapshot (2 active) | Retained in the individual actions; below the three-caller threshold |
| Conditional notification for manual/keyboard runs | FileFingerprint, FolderSnapshot (2 active) | Retained; its policy is not imposed on unrelated actions |
| DPI-aware/maximized monitor movement | MoveToOtherMonitor only | Retained in its action; not generalized merely to reduce its line count |
| Timestamp formatting, file hashing, topmost toggle | One specialized caller each | Retained in action files |

The new helpers preserve the report directory/output formats and keep specialized action behavior in .cs files. Window helpers exclude the desktop/shell as usable action targets, and window closure/permission failures remain ordinary exceptions contained by the host. No changes were made to stored reports, configured triggers or Disabled sources.

WinOps.Extras is a separate optional operation library rather than a collection of host-internal classes. Its sequence representation/order/timing live in Core for local unit tests; the Windows hook/input and file adapters live in Extras and are exercised only in CI. Neither assembly has a recording/playback startup initializer.
