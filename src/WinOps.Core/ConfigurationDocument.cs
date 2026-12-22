using System.Text.RegularExpressions;

namespace WinOps;

public sealed record ConfigurationRow(int Line, string Original, string Trigger, string Action, Binding? Binding, string? Error);

/// <summary>Row projection/editing without disk access. Comments and exact newline styles are preserved.</summary>
public static class ConfigurationDocument
{
    private static Match[] Lines(string text) => Regex.Matches(text, @"[^\r\n]*(?:\r\n|\r|\n|$)").Cast<Match>().Where(m => m.Length > 0).ToArray();
    public static IReadOnlyList<ConfigurationRow> Rows(string text)
    {
        var rows = new List<ConfigurationRow>(); var index = 0;
        foreach (var line in Lines(text))
        {
            index++; var original = line.Value.TrimEnd('\r', '\n'); var trimmed = original.Trim();
            if (trimmed.Length == 0 || trimmed.StartsWith('#') || trimmed.StartsWith(';')) continue;
            var equals = ActionCall.Separator(original);
            var trigger = equals < 0 ? original : original[..equals].Trim();
            var action = equals < 0 ? "" : original[(equals + 1)..].Trim();
            try
            {
                var binding = Configuration.Parse(trimmed).Single() with { SourceLine = index };
                rows.Add(new(index, original, trigger.Length == 0 ? "Manual" : trigger, action, binding, null));
            }
            catch (FormatException ex) { rows.Add(new(index, original, trigger, action, null, ex.Message.Replace("WinOps.config(1)", $"WinOps.config({index})", StringComparison.Ordinal))); }
        }
        return rows;
    }
    public static string Replace(string snapshot, ConfigurationRow row, Binding replacement)
    {
        var lines = Lines(snapshot);
        if (row.Line < 1 || row.Line > lines.Length) throw new InvalidOperationException("The configuration row no longer exists. Reopen Configuration.");
        var line = lines[row.Line - 1]; var original = line.Value.TrimEnd('\r', '\n');
        if (original != row.Original) throw new InvalidOperationException("The configuration row changed. Reopen Configuration before editing.");
        return snapshot.Remove(line.Index, original.Length).Insert(line.Index, replacement.ConfigLine);
    }
}
