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
    public void Execute(ActionContext context)
    {
        // Combined read-only examples: mouse, keyboard, and file system.
        var position = Cursor.Position;
        var shiftDown = (GetAsyncKeyState((int)Keys.ShiftKey) & 0x8000) != 0;
        var fileCount = Directory.EnumerateFiles(AppContext.BaseDirectory).Count();
        context.Log($"Mouse: {position}; Shift: {shiftDown}; local files: {fileCount}; window: 0x{context.ForegroundWindow:X}");
    }

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int virtualKey);
}
