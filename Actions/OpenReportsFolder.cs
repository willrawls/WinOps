using System.Diagnostics;
using System.IO;
using WinOps;

public sealed class OpenReportsFolder : IWinOpsAction
{
    public string Description => "Open Documents/WinOps/Reports in Explorer to review folder snapshots and file fingerprints.";
    public ActionCategory Category => ActionCategory.FileSystem;

    public void Execute(ActionContext context)
    {
        var path = Path.Combine(context.DataDirectory, "Reports"); Directory.CreateDirectory(path);
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    }
}
