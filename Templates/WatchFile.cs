// Template: copy through New or rename the class/file together before placing it directly in Actions. Saving this template only affects future copies.
using System; // Basic CLR types and time values.
using System.Collections.Generic;
using System.ComponentModel; // Win32Exception preserves useful native error information.
using System.Diagnostics;
using System.Drawing;
using System.IO; // Use absolute paths and explicit UTF-8 for persistent files.
using System.Linq;
using System.Runtime.InteropServices; // Declare only the native APIs this action actually uses.
using System.Text; // Encoding.UTF8 and efficient string construction.
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks; // Available for finite helper work; do not make Execute async void.
using System.Windows.Forms; // Desktop geometry/input helpers; Execute itself has no UI message loop.
using WinOps; // The shared action contract and host-provided context services.

public sealed class WatchFile : IWatchAction
{
    // Cached for Run Action tooltips and Actions.md; keep this getter side-effect free.
    public string Description => "Check the selected file for changes and read UTF-8 text into diagnostic trace output. Customize Execute for your workflow.";
    // Descriptive metadata; it does not limit which APIs the action can call.
    public ActionCategory Category => ActionCategory.FileSystem;
    // Declares the file/folder input the host must supply before Execute.
    public ActionInputKind Input => ActionInputKind.File;
    // New Watch File copies the user's selected path and H/M/S values into these properties.
    // Environment variables expand in the host; this source value overrides a watch binding path.
    public string WatchPath => @"%USERPROFILE%\Path\Filename.xyz";
    // Zero uses filesystem events; a positive whole-second value enables change polling.
    public TimeSpan WatchInterval => new TimeSpan(0, 0, 5);

    // Execute runs on the serialized worker. Use context.CopyText for STA clipboard work.
    public void Execute(ActionContext context)
    {
        var file = context.FilePath ?? Environment.ExpandEnvironmentVariables(WatchPath);
        if (!File.Exists(file)) return; // A deletion is also a change.
        var text = File.ReadAllText(file, Encoding.UTF8);
        context.Log($"Read {text.Length} characters from {file}");
    }
}
