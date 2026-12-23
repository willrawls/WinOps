using System.Text;
using System.Text.RegularExpressions;
using System.Globalization;

namespace WinOps;

public sealed record LogEntry(string DateTime, string Command, string Details, string Text)
{
    // Keep the timestamp as written (including its offset) in Text and tooltips, but use a
    // compact 12-hour date/time for the table. Unrecognized legacy values remain readable.
    public string DisplayTime => DateTimeOffset.TryParse(DateTime, CultureInfo.InvariantCulture, DateTimeStyles.None, out var value)
        ? value.ToString("MMM d, yyyy h:mm:ss tt", CultureInfo.InvariantCulture) : DateTime;
}

/// <summary>Groups each timestamped header with its full multiline exception/details; no file access.</summary>
public static class LogDocument
{
    public static IReadOnlyList<LogEntry> Parse(string content)
    {
        var entries = new List<LogEntry>(); var text = new StringBuilder();
        var time = ""; var command = "UNKNOWN"; var details = "";
        void Flush()
        {
            if (text.Length > 0) entries.Add(new(time, command, details, text.ToString()));
            text.Clear();
        }
        foreach (Match line in Regex.Matches(content, @"[^\r\n]*(?:\r\n|\r|\n|$)"))
        {
            if (line.Length == 0) continue;
            var value = line.Value.TrimEnd('\r', '\n');
            var header = Regex.Match(value, @"^(?<time>\d{4}-\d{2}-\d{2}T\S+)\s+\[(?<command>[^\]\r\n]+)\]\s?(?<details>.*)$");
            if (header.Success)
            {
                Flush(); time = header.Groups["time"].Value; command = header.Groups["command"].Value; details = header.Groups["details"].Value;
            }
            else if (text.Length == 0) { time = ""; command = "UNKNOWN"; details = value; }
            text.Append(line.Value);
        }
        Flush(); return entries;
    }
}
