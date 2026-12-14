namespace WinOps;

public static class ActionFiles
{
    // Only direct children of Actions are executable sources. Disabled contents are never read or compiled.
    public static HashSet<string> DisabledNames(string directory, string? additionalActiveName = null)
    {
        var actions = Path.Combine(directory, "Actions");
        var disabled = Path.Combine(actions, "Disabled");
        var names = new HashSet<string>(StringComparer.Ordinal);
        if (!Directory.Exists(disabled)) return names;
        var active = Directory.GetFiles(actions, "*.cs").Select(Path.GetFileNameWithoutExtension).ToHashSet(StringComparer.Ordinal);
        if (additionalActiveName != null) active.Add(additionalActiveName);
        foreach (var file in Directory.EnumerateFiles(disabled, "*.cs", new EnumerationOptions
        {
            RecurseSubdirectories = true, IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint, MatchCasing = MatchCasing.CaseInsensitive
        }))
        {
            var name = Path.GetFileNameWithoutExtension(file);
            if (!active.Contains(name)) names.Add(name);
        }
        return names;
    }

    public static IReadOnlyList<Binding> ReadBindings(string directory, string content, string? additionalActiveName = null)
    {
        var disabled = DisabledNames(directory, additionalActiveName);
        if (disabled.Count == 0) return Configuration.Parse(content, validateWatchDuplicates: false);
        var lines = content.Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i].Trim();
            if (line.StartsWith('#') || line.StartsWith(';')) continue;
            var equals = line.LastIndexOf('=');
            if (equals >= 0 && disabled.Contains(line[(equals + 1)..].Trim())) lines[i] = "";
        }
        // Blank inactive lines rather than removing them, preserving error line numbers.
        return Configuration.Parse(string.Join('\n', lines), validateWatchDuplicates: false);
    }
}
