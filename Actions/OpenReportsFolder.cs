// Action source: the public class name must match this filename. The host constructs a fresh instance per invocation and catches ordinary execution exceptions.
using System.Diagnostics;
using System.IO; // Use absolute paths and explicit UTF-8 for persistent files.
using WinOps; // The shared action contract and host-provided context services.

public sealed class OpenReportsFolder : IWinOpsAction
{
    // Cached for Run Action tooltips and Actions.md; keep this getter side-effect free.
    public string Description => "Open Documents/WinOps/Reports in Explorer to review folder snapshots and file fingerprints.";
    // Descriptive metadata; it does not limit which APIs the action can call.
    public ActionCategory Category => ActionCategory.FileSystem;

    // Execute runs on the serialized worker. Use context.CopyText for STA clipboard work.
    public void Execute(ActionContext context)
    {
        var path = Path.Combine(context.DataDirectory, "Reports"); Directory.CreateDirectory(path);
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    }
}
