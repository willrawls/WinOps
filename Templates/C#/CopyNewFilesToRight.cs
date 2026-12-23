// Template: choose a new action name in WinOps; creation renames this class and copies it to Actions.
// Source and Destination are literal folder arguments. Setup/compilation never copies data.
using System;
using System.Collections.Generic;
using System.IO;
using WinOps;

public sealed class CopyNewFilesToRight : IWinOpsAction
{
    // Keep metadata free of side effects: the host reads it during compilation and documentation generation.
    public string Description => "Recursively copy missing files from Source to Destination, preserving relative folders. Replace an existing destination file only when it is smaller than its source. Equal-sized/larger files are unchanged. Creates missing directories; never deletes files. A checked preview requires Proceed within 30 seconds; Cancel or timeout changes nothing. Manual runs prompt for Source and Destination; configured triggers accept two folder arguments.";
    public ActionCategory Category => ActionCategory.FileSystem;
    public ActionInputKind Input => ActionInputKind.FolderPair;
    public IReadOnlyList<ActionParameter> Parameters => new ActionParameter[]
    {
        new("Source", ActionInputKind.Folder, MustExist: true),
        new("Destination", ActionInputKind.Folder)
    };

    public void Execute(ActionContext context)
    {
        if (context.Arguments.Count != 2)
            throw new ArgumentException("CopyNewFilesToRight requires Source and Destination. Configure =CopyNewFilesToRight(\"C:\\Source\",\"D:\\Destination\") or prefix it with a hotkey.");
        var cancelled = false;
        var result = RecursiveCopy.Run(context.Arguments[0], context.Arguments[1], new Disk(), preview =>
        {
            var selected = context.ReviewCopy(preview);
            cancelled = selected == null;
            return selected;
        });
        if (cancelled) { context.Notify("Copy cancelled; no files or folders were changed."); return; }
        context.Notify($"Copied {result.Copied} new files; replaced {result.Replaced} smaller files; skipped {result.Skipped} equal-sized/larger files.");
    }

    // Also callable from other C# code. The host contains execution failures and identifies this action in the log.
    public CopyResult Copy(string source, string destination) => RecursiveCopy.Run(source, destination, new Disk());

    private sealed class Disk : ICopyFileSystem
    {
        public FileAttributes? Attributes(string path)
        {
            try { return File.GetAttributes(path); }
            catch (FileNotFoundException) { return null; }
            catch (DirectoryNotFoundException) { return null; }
            // Access-denied and other IO failures must propagate rather than masquerading as missing files.
        }
        public IEnumerable<string> Children(string directory) => Directory.EnumerateFileSystemEntries(directory);
        public long Length(string path) => new FileInfo(path).Length;
        public void CreateDirectory(string path) => Directory.CreateDirectory(path);
        public void CopyFile(string source, string destination, bool overwrite)
        {
            // Stage beside the destination so a failed copy cannot truncate an existing file.
            var temporary = destination + ".winops-" + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.Copy(source, temporary, overwrite: false);
                // Recheck size if another process created/grew the destination during the copy.
                if (File.Exists(destination) && new FileInfo(destination).Length >= new FileInfo(temporary).Length) return;
                File.Move(temporary, destination, overwrite);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            { throw new IOException($"Copy failed from '{source}' to '{destination}': {ex.Message}", ex); }
            finally
            {
                if (File.Exists(temporary))
                {
                    // File.Copy preserves read-only attributes; clear those on our own staging file only.
                    File.SetAttributes(temporary, FileAttributes.Normal);
                    File.Delete(temporary);
                }
            }
        }
    }
}
