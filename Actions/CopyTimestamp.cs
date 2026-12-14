// Action source: the public class name must match this filename. The host constructs a fresh instance per invocation and catches ordinary execution exceptions.
using System; // Basic CLR types and time values.
using System.Globalization;
using WinOps; // The shared action contract and host-provided context services.

public sealed class CopyTimestamp : IWinOpsAction
{
    // Cached for Run Action tooltips and Actions.md; keep this getter side-effect free.
    public string Description => "Copy the current local date, time, and UTC offset to the clipboard, ready to paste into notes, code, or messages.";
    // Descriptive metadata; it does not limit which APIs the action can call.
    public ActionCategory Category => ActionCategory.Keyboard;

    // Execute runs on the serialized worker. Use context.CopyText for STA clipboard work.
    public void Execute(ActionContext context)
    {
        var text = DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture);
        context.CopyText(text);
        context.Notify("Timestamp copied: " + text);
    }
}
