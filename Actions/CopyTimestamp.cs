using System;
using System.Globalization;
using WinOps;

public sealed class CopyTimestamp : IWinOpsAction
{
    public string Description => "Copy the current local date, time, and UTC offset to the clipboard, ready to paste into notes, code, or messages.";
    public ActionCategory Category => ActionCategory.Keyboard;

    public void Execute(ActionContext context)
    {
        var text = DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture);
        context.CopyText(text);
        context.Notify("Timestamp copied: " + text);
    }
}
