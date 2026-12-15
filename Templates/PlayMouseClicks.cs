// Opt-in example: choose a recorded JSON file; no automatic trigger is installed.
using System;
using WinOps;
using WinOps.Extras;

public sealed class PlayMouseClicks : IWinOpsAction
{
    public string Description => "Replay a selected mouse-click JSON sequence once, after a three-second delay. Escape cancels. Coordinates are physical desktop pixels; use the same monitor layout and application state as the recording.";
    public ActionCategory Category => ActionCategory.Mouse;
    public ActionInputKind Input => ActionInputKind.File;
    public void Execute(ActionContext context)
    {
        var sequence = MouseSequenceFiles.Load(context.FilePath ?? throw new ArgumentException("Choose a recorded mouse sequence JSON file."));
        context.Notify($"Replaying {sequence.Clicks.Count} clicks in 3 seconds. Escape cancels.");
        try
        {
            MousePlayback.PlayAsync(sequence).GetAwaiter().GetResult();
            context.Notify("Mouse playback finished.");
        }
        catch (OperationCanceledException) { context.Notify("Mouse playback canceled."); }
    }
}
