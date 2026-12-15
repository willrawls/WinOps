// Opt-in example: never starts at load/startup, and has no default trigger.
using System;
using System.IO;
using System.Threading;
using WinOps;
using WinOps.Extras;

public sealed class RecordMouseClicks : IWinOpsAction
{
    public string Description => "Record left/right/middle click positions and pauses to a JSON file under Documents/WinOps/Macros. Starts after three seconds. Escape stops recording; the limit is 60 seconds. Does not record typed text or drags.";
    public ActionCategory Category => ActionCategory.Mouse;
    public void Execute(ActionContext context)
    {
        context.Notify("Recording starts in 3 seconds. Click normally; Escape stops. Maximum 60 seconds.");
        Thread.Sleep(3000); // Let the tray close before observing clicks.
        var sequence = MouseRecorder.RecordAsync(new MouseRecordingOptions { MaximumDuration = TimeSpan.FromSeconds(60) }).GetAwaiter().GetResult();
        if (sequence.Clicks.Count == 0) { context.Notify("No clicks recorded; no file written."); return; }
        var folder = Path.Combine(context.DataDirectory, "Macros"); Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, "MouseClicks-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + ".json");
        MouseSequenceFiles.Save(path, sequence); // Refuses to overwrite an existing file.
        context.Notify($"Saved {sequence.Clicks.Count} clicks: {path}");
    }
}
