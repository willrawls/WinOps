using System.Reflection;
using WinOps;

internal static partial class Program
{
    private static void UnboundAndErrorChecks()
    {
        Test("Blank trigger declares a manual action and round-trips", () =>
        {
            var binding = Configuration.Parse(" = CopyTimestamp ").Single();
            Equal(binding.Kind, TriggerKind.Unbound); Equal(binding.HasTrigger, false); Equal(binding.Hotkey, default(Hotkey));
            Equal(binding.ConfigLine, "=CopyTimestamp"); Equal(binding.SourceLine, 1);
        });
        Test("Multiple and repeated unbound entries do not reserve a shared key", () =>
        {
            var bindings = Configuration.Parse("=One\n=Two\n=One\nCtrl+A=One"); Equal(bindings.Count, 4);
            Equal(bindings.Count(binding => binding.HasTrigger), 1);
            Equal(BindingConflicts.Overlap(bindings[0], bindings[1]), false); Equal(BindingConflicts.Overlap(bindings[0], bindings[3]), false);
        });
        Test("Unbound action names still follow legal class name rules", () =>
        {
            Throws<FormatException>(() => Configuration.Parse("=../Escape"), "Invalid action name");
            Throws<FormatException>(() => Configuration.Parse("="), "Expected");
            Throws<FormatException>(() => Configuration.Parse("=MyAction.cs"), "Invalid action name");
            Equal(Configuration.Parse("=_Action123").Single().ActionName, "_Action123");
        });
        Test("Unbound entries do not hide duplicate automatic keys", () =>
            Throws<FormatException>(() => Configuration.Parse("=One\nCtrl+A=First\nControl+A=Second"), "already used by action 'First'"));
        Test("Invalid shortcuts identify action and original config line", () =>
        {
            var error = Throws<FormatException>(() => Configuration.Parse("# comment\n=Manual\nCtrl++=BrokenKeys"));
            Contains(error.Message, "WinOps.config(3)"); Contains(error.Message, "action 'BrokenKeys'"); Contains(error.Message, "Invalid hotkey");
        });
        Test("Invalid watch paths identify the configured action", () =>
        {
            var error = Throws<FormatException>(() => Configuration.Parse("WatchFile:relative=InspectFile"));
            Contains(error.Message, "InspectFile"); Contains(error.Message, "absolute");
        });
        Test("Catalog shows explicit manual declarations as Unbound", () =>
        {
            var text = ActionDocumentationRenderer.Render(["Manual", "Mixed"], Configuration.Parse("=Manual\n=Mixed\nCtrl+A=Mixed"));
            Contains(text, "`Manual` | Unbound"); Contains(text, "`Mixed` | `Ctrl+A`");
            if (text.Contains("``", StringComparison.Ordinal)) throw new Exception("An unbound declaration rendered as an empty shortcut.");
        });
        Test("Action wrappers expose the useful constructor exception", () =>
        {
            var error = new TargetInvocationException(new TypeInitializationException("ActionType", new InvalidOperationException("Constructor failed")));
            Equal(ErrorText.Message(error), "Constructor failed");
            Equal(ErrorText.Message(new AggregateException(new Exception("single failure"))), "single failure");
        });
        Test("Multiple failures retain the aggregate message", () =>
        {
            var error = new AggregateException(new Exception("one"), new Exception("two"));
            Contains(ErrorText.Message(error), "one"); Contains(ErrorText.Message(error), "two");
        });
        Test("Error balloon includes action, useful cause and log click hint", () =>
        {
            var text = ErrorText.Notification("Action 'Example' failed", new TargetInvocationException(new Exception("Disk unavailable")));
            Contains(text, "Example"); Contains(text, "Disk unavailable"); Contains(text, "Click to open the log");
        });
        Test("Long multiline error balloons stay bounded and preserve action first", () =>
        {
            var text = ErrorText.Notification("Loading action 'BadSource'", new string('x', 1000) + "\nsecond diagnostic");
            Contains(text, "BadSource"); Contains(text, "Click to open the log");
            if (text.Length > 255 || text.Contains('\n') || text.Contains("second diagnostic", StringComparison.Ordinal)) throw new Exception("Unbounded/multiline balloon.");
        });
        Test("Error notification click requests the log once", () =>
        {
            var route = new ErrorNotificationState(); Equal(route.ConsumeLogRequest(), false); route.ErrorShown();
            Equal(route.ConsumeLogRequest(), true); Equal(route.ConsumeLogRequest(), false);
        });
        Test("Informational notification clicks do not open the log", () =>
        {
            var route = new ErrorNotificationState(); route.ErrorShown(); route.InformationShown(); Equal(route.ConsumeLogRequest(), false);
            route.ErrorShown(); Equal(route.ConsumeLogRequest(), true);
        });
    }
}
