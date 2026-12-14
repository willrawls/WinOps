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

public sealed class WatchFile : IWatchAction
{
    public string Description => "Check the selected file for changes and read UTF-8 text into diagnostic trace output. Customize Execute for your workflow.";
    public ActionCategory Category => ActionCategory.FileSystem;
    public ActionInputKind Input => ActionInputKind.File;
    // New Watch File copies the user's selected path and H/M/S values into these properties.
    public string WatchPath => @"%USERPROFILE%\Path\Filename.xyz";
    public TimeSpan WatchInterval => new TimeSpan(0, 0, 5);

    public void Execute(ActionContext context)
    {
        var file = context.FilePath ?? Environment.ExpandEnvironmentVariables(WatchPath);
        if (!File.Exists(file)) return; // A deletion is also a change.
        var text = File.ReadAllText(file, Encoding.UTF8);
        context.Log($"Read {text.Length} characters from {file}");
    }
}
