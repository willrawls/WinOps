using WinOps;

internal static partial class Program
{
    private static void LogDocumentChecks()
    {
        Test("Log groups exception continuation lines under their header", () =>
        {
            var text = "2026-12-22T10:00:00.0000000-08:00 [STARTUP] Started\r\n" +
                "2026-12-22T10:00:01.0000000-08:00 [ERROR] Action failed\r\nSystem.Exception: problem\r\n   at Example.Run()\r\n" +
                "2026-12-22T10:00:02.0000000-08:00 [SHUTDOWN] Stopped\r\n";
            var entries = LogDocument.Parse(text); Equal(entries.Count, 3);
            Equal(entries[1].Command, "ERROR"); Equal(entries[1].Details, "Action failed");
            Equal(entries[1].DateTime, "2026-12-22T10:00:01.0000000-08:00");
            Contains(entries[1].Text, "System.Exception: problem\r\n   at Example.Run()");
            Equal(string.Concat(entries.Select(entry => entry.Text)), text);
        });
        Test("Log handles LF, missing final newline and duplicate timestamps", () =>
        {
            var text = "2026-12-22T10:00:00Z [WARNING] First\ncontinued\n2026-12-22T10:00:00Z [ERROR] Second";
            var entries = LogDocument.Parse(text); Equal(entries.Count, 2); Equal(entries[1].Details, "Second");
            Equal(string.Concat(entries.Select(entry => entry.Text)), text);
        });
        Test("Log retains damaged/orphan text instead of dropping it", () =>
        {
            var text = "orphan stack trace\n next line\n2026-12-22T10:00:00Z [STARTUP] Ready\n";
            var entries = LogDocument.Parse(text); Equal(entries[0].Command, "UNKNOWN"); Equal(entries[0].Details, "orphan stack trace");
            Equal(string.Concat(entries.Select(entry => entry.Text)), text);
        });
        Test("Log accepts empty files and blank header details", () =>
        {
            Equal(LogDocument.Parse("").Count, 0);
            var entry = LogDocument.Parse("2026-12-22T10:00:00Z [ERROR] \nexception").Single();
            Equal(entry.Details, ""); Contains(entry.Text, "exception");
        });
        Test("Log table timestamps are readable without altering original entry text", () =>
        {
            var entry = LogDocument.Parse("2026-12-22T14:26:09.1234567-08:00 [STARTUP] Ready\n").Single();
            Equal(entry.DisplayTime, "Dec 22, 2026 2:26:09 PM"); Contains(entry.Text, "14:26:09.1234567-08:00");
            Equal(LogDocument.Parse("2026-01-02T00:01:02Z [ERROR] Example").Single().DisplayTime, "Jan 2, 2026 12:01:02 AM");
            Equal(new LogEntry("old timestamp", "UNKNOWN", "", "original").DisplayTime, "old timestamp");
        });
    }
}
