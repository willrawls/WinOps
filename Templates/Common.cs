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

public sealed class Common : IWinOpsAction
{
    public string Description => "Read cursor, keyboard, and selected folder/file information. Replace this description with what your action does.";
    public ActionCategory Category => ActionCategory.Common;
    public ActionInputKind Input => ActionInputKind.FolderOrFile;
    public void Execute(ActionContext context)
    {
        // Combined read-only examples: mouse, keyboard, and file system.
        var position = Cursor.Position;
        var shiftDown = (GetAsyncKeyState((int)Keys.ShiftKey) & 0x8000) != 0;
        var directory = context.FolderPath ?? (context.FilePath is string path ? Path.GetDirectoryName(path)! : AppContext.BaseDirectory);
        var fileCount = Directory.EnumerateFiles(directory).Count();
        context.Log($"Mouse: {position}; Shift: {shiftDown}; local files: {fileCount}; window: 0x{context.ForegroundWindow:X}");
    }

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int virtualKey);
}
