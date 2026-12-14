// Template: copy through New or rename the class/file together before placing it directly in Actions. Saving this template only affects future copies.
// Copy to Actions/<YourAction>.cs and rename the public class to <YourAction>.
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

public sealed class FileSystem : IWatchAction
{
    // Cached for Run Action tooltips and Actions.md; keep this getter side-effect free.
    public string Description => "Read a selected file or list the files in a selected folder. Replace this description with what your action does.";
    // Descriptive metadata; it does not limit which APIs the action can call.
    public ActionCategory Category => ActionCategory.FileSystem;
    // Declares the file/folder input the host must supply before Execute.
    public ActionInputKind Input => ActionInputKind.FolderOrFile;
    // Environment variables expand in the host; this source value overrides a watch binding path.
    public string WatchPath => @"%USERPROFILE%\Documents";
    // Zero uses filesystem events; a positive whole-second value enables change polling.
    public TimeSpan WatchInterval => TimeSpan.Zero;
    // Execute runs on the serialized worker. Use context.CopyText for STA clipboard work.
    public void Execute(ActionContext context)
    {
        // Watch File supplies the selected full path, even for a deletion/recreation event.
        if (context.FilePath is string watchedFile)
        {
            if (File.Exists(watchedFile))
            {
                var text = File.ReadAllText(watchedFile, Encoding.UTF8);
                context.Log($"Read {text.Length} characters from {watchedFile}"); // Debug trace, not WinOps.log.
            }
            return;
        }
        // Watch Folder supplies its selected absolute path; keyboard/mouse triggers use the app folder.
        var directory = context.FolderPath ?? AppContext.BaseDirectory;
        foreach (var file in Directory.EnumerateFiles(directory))
            context.Log(Path.GetFileName(file));
        // For text files, pass Encoding.UTF8 explicitly to File.ReadAllText/WriteAllText.
    }
}
