# WinOps.Extras.dll

## TL;DR

Use **Actions → Run → Record Mouse Clicks** to record left/right/middle clicks, then **Play Mouse Clicks** to choose a recording and replay it once. Recording starts after three seconds; Escape finishes it, with a 60-second limit. Playback also has a three-second start delay and Escape cancels it. Both are unbound by default.

[Back to the user guide](../README.md) · [WinOps.dll API](WinOps-API.md)

Nothing records or sends input at assembly load, action compilation or startup. Calling the recording/playback functions is explicit. Native capture/input operations are tested only in Windows CI, never by the local Core unit runner.

## API

All types below use `using WinOps.Extras;`.

| API | Purpose |
| --- | --- |
| `MouseRecorder.RecordAsync(options?, cancellationToken)` | Capture button-down positions/timing until Escape, duration/count limit or cancellation |
| `MouseRecordingOptions` | MaximumDuration (60 seconds by default, maximum one hour), MaximumClicks (10000), optional X buttons/injected input |
| `MousePlayback.PlayAsync(sequence, options?, cancellationToken)` | Replay once; Escape/cancellation checked throughout start delay and pauses |
| `MousePlaybackOptions` | Speed (0.1–10; default 1), StartDelay (0–60 seconds; default 3) |
| `DesktopMouse.Position`, `VirtualDesktop` | Current physical mouse position and virtual-desktop rectangle |
| `DesktopMouse.MoveTo(Point)` / `Click(Point, button)` | Explicit immediate pointer movement/click |
| `MouseSequenceFiles.Load(path)` / `Save(path, sequence)` | Bounded JSON read; UTF-8 atomic create that refuses to overwrite |
| `MouseSequence.Clicks`, `Duration`, `ToJson()`, `ParseJson(json)`, `Offset(dx,dy)` | Pure immutable data, JSON and coordinate translation (implemented in Core) |
| `MouseSequenceBuilder.Add(button, point, elapsedMilliseconds)` | Build a sequence from timestamped events; first pause is measured from recording start |
| `MouseSequencePlayer.PlayAsync(...)` | Pure ordering engine with injected pause/click delegates; used by native playback and unit tests |
| `MouseTiming.ScalePause(...)`, `Normalize(...)` | Pure speed and physical-to-absolute coordinate arithmetic |

```csharp
var sequence = MouseRecorder.RecordAsync(
    new MouseRecordingOptions { MaximumDuration = TimeSpan.FromSeconds(60) },
    cancellationToken).GetAwaiter().GetResult();
MouseSequenceFiles.Save(fullNewJsonPath, sequence);

var saved = MouseSequenceFiles.Load(fullJsonPath);
MousePlayback.PlayAsync(saved,
    new MousePlaybackOptions { Speed = 1, StartDelay = TimeSpan.FromSeconds(3) },
    cancellationToken).GetAwaiter().GetResult();
```

The host action contract is synchronous; keep asynchronous work inside Execute's lifetime. Standalone async applications can await these calls normally. CancellationToken cancellation throws `OperationCanceledException`; recording stopped with Escape returns the partial sequence normally. The example playback action treats Escape as expected cancellation and shows a notification rather than logging an error.

## What is recorded

The temporary in-process mouse hook captures only button-down events with desktop X/Y, button and elapsed pause. It does not store typed keys, text, window titles, screenshots, movement paths, drags or button-hold durations. Escape is polled solely as a stop signal; there is no keyboard hook. Clicks continue to the target app normally. A short dedicated message-pump thread owns the hook; cleanup happens before its task completes. A stopped host does not interrupt an already-running action, so use Escape to finish/cancel it.

Synthetic/injected clicks and X buttons are excluded by default. `IncludeInjectedClicks` exists for deliberately controlled automation/CI; it is not enabled by the example recording action. `IncludeXButtons` enables XButton1/2. Ordinary double-clicks appear as two timed button-down events.

## Playback behavior and limitations

Playback affects the real desktop. Bring the intended applications into the recorded arrangement during the three-second delay. Use recordings you intend to run. Replay uses absolute physical desktop pixels, including negative coordinates on monitors to the left/above the primary. Speed changes pauses only. Replay is finite and never loops by default.

The library validates all points before the first click, and validates again while sending. Monitor changes or an unavailable/elevated desktop can make input fail. Native input is subject to Windows integrity/permission boundaries; this library does not bypass them. On a partial click-injection failure it attempts button-up cleanup before propagating the error. The original cursor location is not restored automatically.

There is no target-window recognition, image matching, automatic wait-for-page-load or application-state recovery. The recording must be used with the intended application state and display layout. An event may not reach this process when Windows filters input; a recorded hook timing is not a guarantee that an application finished handling the preceding click.

## File format

```json
{
  "Version": 1,
  "Clicks": [
    { "X": 300, "Y": 200, "Button": "Left", "PauseMilliseconds": 500 },
    { "X": -700, "Y": 450, "Button": "Right", "PauseMilliseconds": 1200 }
  ]
}
```

Version 1 supports 10000 clicks and at most one hour of total recorded pauses. Parsing rejects unknown versions, invalid buttons, negative pauses and oversized JSON. Coordinates use signed integers. Offset creates a new sequence and checks integer overflow; it does not mutate the original. Recordings are data only and contain no executable commands.

The Record Mouse Clicks example writes unique JSON files under `%USERPROFILE%\Documents\WinOps\Macros`; it does not overwrite previous recordings or save an empty recording. Playback asks for a file using the normal recent-path dialog. The matching templates can be copied through **Actions → New**. No default configuration binding was added, so recording/playback cannot start from an existing shortcut or file watch accidentally.
