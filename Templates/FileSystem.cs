// Copy to Actions/<YourAction>.cs and rename the public class to <YourAction>.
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

public sealed class FileSystem : IWatchAction
{
    public string Description => "Read a selected file or list the files in a selected folder. Replace this description with what your action does.";
    public ActionCategory Category => ActionCategory.FileSystem;
    public ActionInputKind Input => ActionInputKind.FolderOrFile;
    public string WatchPath => @"%USERPROFILE%\Documents";
    public TimeSpan WatchInterval => TimeSpan.Zero;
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
