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
using WinOps.Extras; // Explicit mouse recording/playback; loading the DLL performs no input operations.
using WinOps; // The shared action contract and host-provided context services.

public sealed class Common : IWinOpsAction
{
    // Cached for Run Action tooltips and Actions.md; keep this getter side-effect free.
    public string Description => "Read cursor, keyboard, and selected folder/file information. Replace this description with what your action does.";
    // Descriptive metadata; it does not limit which APIs the action can call.
    public ActionCategory Category => ActionCategory.Common;
    // Declares the file/folder input the host must supply before Execute.
    public ActionInputKind Input => ActionInputKind.FolderOrFile;
    // Execute runs on the serialized worker. Use context.CopyText for STA clipboard work.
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
