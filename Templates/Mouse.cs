// Copy to Actions/<YourAction>.cs and rename the public class to <YourAction>.
// Common imports cover native windows/input, geometry, files, diagnostics, JSON, and threading.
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

public sealed class Mouse : IWinOpsAction
{
    public string Description => "Read the mouse cursor's desktop coordinates. Replace this description with what your action does.";
    public ActionCategory Category => ActionCategory.Mouse;
    public void Execute(ActionContext context)
    {
        // Mouse-only example: read the cursor's desktop coordinates.
        // Cursor.Position can also be assigned a Point to move it.
        var position = Cursor.Position;
        context.Log($"Mouse position: {position.X}, {position.Y}");
    }
}
