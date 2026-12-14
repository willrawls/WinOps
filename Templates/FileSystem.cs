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

public sealed class FileSystem : IWinOpsAction
{
    public void Execute(ActionContext context)
    {
        // File-system-only example: list files beside WinOps.exe, without changing them.
        var directory = AppContext.BaseDirectory;
        foreach (var file in Directory.EnumerateFiles(directory))
            context.Log(Path.GetFileName(file));
        // For text files, pass Encoding.UTF8 explicitly to File.ReadAllText/WriteAllText.
    }
}
