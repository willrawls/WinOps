// Template: copy through New or rename the class/file together before placing it directly in Actions. Saving this template only affects future copies.
// Copy to Actions/<YourAction>.cs and rename the public class to <YourAction>.
// Common imports cover native windows/input, geometry, files, diagnostics, JSON, and threading.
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

public sealed class Mouse : IWinOpsAction
{
    // Cached for Run Action tooltips and Actions.md; keep this getter side-effect free.
    public string Description => "Read the mouse cursor's desktop coordinates. Replace this description with what your action does.";
    // Descriptive metadata; it does not limit which APIs the action can call.
    public ActionCategory Category => ActionCategory.Mouse;
    // Execute runs on the serialized worker. Use context.CopyText for STA clipboard work.
    public void Execute(ActionContext context)
    {
        // Mouse-only example: read the cursor's desktop coordinates.
        // Cursor.Position can also be assigned a Point to move it.
        var position = Cursor.Position;
        context.Log($"Mouse position: {position.X}, {position.Y}");
    }
}
