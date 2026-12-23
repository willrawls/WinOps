using System.Text;

namespace WinOps;

/// <summary>Validate a prospective snapshot before atomically replacing only the requested row.</summary>
public static class ConfigurationEditor
{
    public static void Save(string directory, string snapshot, ConfigurationRow row, Binding replacement,
        IReadOnlyDictionary<string, CompiledAction> actions, Action<IReadOnlyList<Binding>> validate)
    {
        var path = Path.Combine(directory, "WinOps.config");
        var updated = ConfigurationDocument.Replace(snapshot, row, replacement);
        if (File.ReadAllText(path, Encoding.UTF8) != snapshot) throw new IOException("Configuration changed while this editor was open. Reopen the row before saving.");
        using var prepared = PreparedReload.Prepare(directory, actions, updated);
        var action = prepared.Actions[replacement.ActionName].Metadata;
        ValidateParameters(action, replacement);
        if (replacement.Kind is TriggerKind.WatchFolder or TriggerKind.WatchFile && action.Watch is { } watch &&
            !string.Equals(Path.GetFullPath(Environment.ExpandEnvironmentVariables(watch.Path)), replacement.Path, StringComparison.OrdinalIgnoreCase))
            throw new FormatException("This action declares its watch path in its .cs file. Edit that source to change its watch path.");
        validate(prepared.Bindings);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, updated, new UTF8Encoding(File.ReadAllBytes(path).Take(3).SequenceEqual(Encoding.UTF8.Preamble.ToArray())));
            if (File.ReadAllText(path, Encoding.UTF8) != snapshot) throw new IOException("Configuration changed during validation. Reopen the row before saving.");
            File.Move(temporary, path, true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    public static void ValidateParameters(ActionMetadata action, Binding replacement)
    {
        if (action.Parameters.Count > 0 && action.Parameters.Count != replacement.Arguments.Count)
            throw new FormatException($"Action '{action.Name}' requires {action.Parameters.Count} parameters.");
        for (var i = 0; i < action.Parameters.Count; i++)
        {
            var parameter = action.Parameters[i]; var value = Environment.ExpandEnvironmentVariables(replacement.Arguments[i]);
            if (string.IsNullOrWhiteSpace(value)) throw new FormatException(parameter.Name + " is required.");
            if (parameter.Input == ActionInputKind.None) continue;
            if (!Path.IsPathFullyQualified(value)) throw new FormatException(parameter.Name + " must be an absolute path.");
            if (parameter.Input == ActionInputKind.Folder && File.Exists(value)) throw new FormatException(parameter.Name + " must be a folder.");
            if (parameter.Input == ActionInputKind.File && Directory.Exists(value)) throw new FormatException(parameter.Name + " must be a file.");
            if (parameter.MustExist && !(parameter.Input == ActionInputKind.Folder ? Directory.Exists(value) : File.Exists(value)))
                throw new IOException(parameter.Name + " does not exist.");
        }
    }
}
