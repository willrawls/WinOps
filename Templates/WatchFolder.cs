using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using WinOps;

public sealed class WatchFolder : IWatchAction
{
    public string Description => "Check the selected folder for changes and list its immediate files in diagnostic trace output. Customize Execute for your workflow.";
    public ActionCategory Category => ActionCategory.FileSystem;
    public ActionInputKind Input => ActionInputKind.Folder;
    // New Watch Folder copies the user's selected path and H/M/S values into these properties.
    public string WatchPath => @"%USERPROFILE%\Documents";
    public TimeSpan WatchInterval => new TimeSpan(0, 0, 10);

    public void Execute(ActionContext context)
    {
        var folder = context.FolderPath ?? Environment.ExpandEnvironmentVariables(WatchPath);
        if (!Directory.Exists(folder)) return;
        foreach (var file in Directory.EnumerateFiles(folder)) context.Log(Path.GetFileName(file));
    }
}
