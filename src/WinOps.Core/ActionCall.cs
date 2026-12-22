using System.Text;
using System.Text.RegularExpressions;

namespace WinOps;

/// <summary>A config action reference, optionally followed by literal string arguments.</summary>
public sealed record ActionCall(string Name, IReadOnlyList<string> Arguments)
{
    /// <summary>Find '=' outside a trailing argument list, preserving literal equals keys and watch paths.</summary>
    public static int Separator(string line)
    {
        var depth = 0; var quoted = false;
        for (var i = line.Length - 1; i >= 0; i--)
        {
            if (line[i] == '"')
            {
                if (quoted && i > 0 && line[i - 1] == '"') { i--; continue; }
                quoted = !quoted;
            }
            else if (!quoted)
            {
                if (line[i] == ')') depth++;
                else if (line[i] == '(') depth--;
                else if (line[i] == '=' && depth == 0) return i;
            }
        }
        return line.LastIndexOf('='); // Let Parse report malformed/unclosed calls.
    }

    public static ActionCall Parse(string text)
    {
        var open = text.IndexOf('(');
        var name = (open < 0 ? text : text[..open]).Trim();
        if (!Regex.IsMatch(name, @"^[A-Za-z_][A-Za-z0-9_]*$"))
            throw new FormatException($"Invalid action name '{name}'. Use a C# class/file name without .cs.");
        if (open < 0) return new(name, []);
        if (!text.EndsWith(')')) throw new FormatException($"Action '{name}' requires a closing parenthesis.");
        var body = text[(open + 1)..^1];
        if (string.IsNullOrWhiteSpace(body)) return new(name, []);
        var values = new List<string>();
        var value = new StringBuilder();
        var quoted = false; var closed = false; var started = false;
        foreach (var token in Tokenize(body))
        {
            if (token == "\"\"") { value.Append('"'); continue; }
            var c = token[0];
            if (c == '"')
            {
                if (closed || (!quoted && started)) throw new FormatException("Quotes must surround an entire argument.");
                quoted = !quoted; started = true; if (!quoted) closed = true;
            }
            else if (!quoted && c == ',') { values.Add(value.ToString().Trim()); value.Clear(); closed = started = false; }
            else if (!quoted && c is '(' or ')') throw new FormatException("Quote arguments containing parentheses.");
            else if (closed && !char.IsWhiteSpace(c)) throw new FormatException("Expected a comma after a quoted argument.");
            else if (!closed) { value.Append(c); if (!char.IsWhiteSpace(c)) started = true; }
        }
        if (quoted) throw new FormatException("Unclosed argument quote.");
        values.Add(value.ToString().Trim());
        if (values.Any(string.IsNullOrWhiteSpace)) throw new FormatException("Action arguments cannot be empty.");
        return new(name, values.ToArray());
    }

    // Backslashes are literal Windows path characters; only doubled quotes escape a quote.
    private static IEnumerable<string> Tokenize(string text)
    {
        var quoted = false;
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '"' && quoted && i + 1 < text.Length && text[i + 1] == '"') { yield return "\"\""; i++; }
            else { if (text[i] == '"') quoted = !quoted; yield return text[i].ToString(); }
        }
    }

    public string Text => Arguments.Count == 0 ? Name : Name + "(" + string.Join(",", Arguments.Select(value => "\"" + value.Replace("\"", "\"\"") + "\"")) + ")";
}
