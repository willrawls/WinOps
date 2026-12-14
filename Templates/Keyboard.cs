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

public sealed class Keyboard : IWinOpsAction
{
    public string Description => "Read the current Shift-key state. Replace this description with what your action does.";
    public ActionCategory Category => ActionCategory.Keyboard;
    public void Execute(ActionContext context)
    {
        // Keyboard-only example: sample the current Shift state without sending keystrokes.
        var shiftDown = (GetAsyncKeyState((int)Keys.ShiftKey) & 0x8000) != 0;
        context.Log($"Shift is {(shiftDown ? "down" : "up")}");
    }

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int virtualKey);
}
