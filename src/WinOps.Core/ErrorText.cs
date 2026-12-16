// Plain error descriptions shared by parser, loader, runner and notifications; no UI/native services.
using System.Reflection;

namespace WinOps;

public static class ErrorText
{
    public static string Message(Exception exception)
    {
        // Constructors/static initializers wrap the useful action exception. Keep the original
        // exception in the log while exposing its actual cause in the actionable message.
        while (exception is TargetInvocationException or TypeInitializationException ||
               exception is AggregateException { InnerExceptions.Count: 1 })
        {
            if (exception.InnerException == null) break;
            exception = exception.InnerException;
        }
        return exception.Message;
    }

    public static string ConfigLine(int line, string? action, string message)
        => $"WinOps.config({line}){(string.IsNullOrWhiteSpace(action) ? "" : $" [action '{action}']")}: {message}";

    public static string Notification(string operation, Exception exception) => Notification(operation, Message(exception));
    public static string Notification(string operation, string message)
    {
        // Balloon text is bounded. Put operation/action first; full multiline diagnostics stay in the log.
        var first = message.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "Unknown error.";
        var text = operation + ": " + first;
        if (text.Length > 205) text = text[..202] + "…";
        return text + " Click to open the log.";
    }
}

/// <summary>Only the most recent error balloon routes a click to the log; informational balloons do not.</summary>
public sealed class ErrorNotificationState
{
    private bool _openLog;
    public void ErrorShown() => _openLog = true;
    public void InformationShown() => _openLog = false;
    public bool ConsumeLogRequest()
    {
        var result = _openLog;
        _openLog = false;
        return result;
    }
}
