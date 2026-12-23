// Validates and compiles a prospective binding/action before committing it.
// Existing user source/configuration must survive failures and concurrent editor changes.
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace WinOps;

public static class NewTriggerService
{
    // Create source only after validation; if config replacement fails, remove only the exact new file created by this call.
    public static string? Add(string directory, Binding binding, string? newActionName, string? templatePath,
        Action<IReadOnlyList<Binding>>? validateTriggers = null, WatchCreationSettings? watchSettings = null)
    {
        var configPath = Path.Combine(directory, "WinOps.config");
        var before = File.ReadAllText(configPath, Encoding.UTF8);
        var after = before.TrimEnd() + Environment.NewLine + binding.ConfigLine + Environment.NewLine;
        var bindings = ActionFiles.ReadBindings(directory, after, newActionName);
        string? actionPath = null;
        string? source = null;
        ActionMetadata? newMetadata = null;
        if (newActionName != null)
        {
            if (!Regex.IsMatch(newActionName, @"^[A-Za-z_][A-Za-z0-9_]*$") || SyntaxFacts.GetKeywordKind(newActionName) != SyntaxKind.None)
                throw new FormatException("Use a valid C# class name, for example BackupDocuments, without .cs.");
            if (binding.ActionName != newActionName) throw new FormatException("The action name and binding must match.");
            actionPath = Path.Combine(directory, "Actions", newActionName + ".cs");
            if (File.Exists(actionPath)) throw new IOException($"Action '{newActionName}' already exists.");
            if (templatePath == null || !Path.IsPathFullyQualified(templatePath)) throw new FormatException("Choose a template using its full .cs file path.");
            source = RenameTemplate(File.ReadAllText(templatePath, Encoding.UTF8), newActionName);
            if (watchSettings != null) source = WatchTemplates.Apply(source, watchSettings);
            using var compiled = new ActionCompiler().Compile(actionPath, source);
            newMetadata = compiled.Metadata;
            if (watchSettings != null && newMetadata.Watch == null)
                throw new FormatException("Watch templates must implement IWatchAction.");
        }
        else if (!File.Exists(Path.Combine(directory, "Actions", binding.ActionName + ".cs")))
            throw new FileNotFoundException($"Action '{binding.ActionName}' does not exist.");
        // Validate existing sources as well, without changing the active host snapshot.
        using (var current = PreparedReload.Prepare(directory, new Dictionary<string, CompiledAction>()))
        {
            ConfigurationEditor.ValidateParameters(newMetadata ?? current.Actions[binding.ActionName].Metadata, binding);
            bindings = bindings.Select(item =>
            {
                var metadata = item.ActionName == newActionName ? newMetadata! : current.Actions[item.ActionName].Metadata;
                if (item.Kind is TriggerKind.WatchFolder or TriggerKind.WatchFile && metadata.Watch is { } settings)
                    return item with { Text = settings.Path, Path = Path.GetFullPath(Environment.ExpandEnvironmentVariables(settings.Path)) };
                return item;
            }).ToArray();
            foreach (var item in bindings)
            {
                var metadata = item.ActionName == newActionName ? newMetadata! : current.Actions[item.ActionName].Metadata;
                if ((item.Kind is TriggerKind.WatchFolder or TriggerKind.WatchFile && metadata.Input == ActionInputKind.FolderPair) ||
                    (item.Kind == TriggerKind.WatchFolder && metadata.Input == ActionInputKind.File) ||
                    (item.Kind == TriggerKind.WatchFile && metadata.Input == ActionInputKind.Folder))
                    throw new FormatException($"Action '{item.ActionName}' requires {metadata.Input} input, which does not match {item.Kind}.");
            }
        }
        var resolvedWatches = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in bindings)
        {
            if (item.Kind is TriggerKind.WatchFolder or TriggerKind.WatchFile && !resolvedWatches.Add($"{item.Kind}:{item.Path}"))
                throw new FormatException($"Duplicate resolved watch path: {item.Path}");
            if (item.Kind == TriggerKind.WatchFolder && !Directory.Exists(item.Path)) throw new DirectoryNotFoundException(item.Path);
            if (item.Kind == TriggerKind.WatchFile && !File.Exists(item.Path)) throw new FileNotFoundException("Watched file does not exist.", item.Path);
        }
        validateTriggers?.Invoke(bindings);
        var temporary = configPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        var created = false;
        try
        {
            if (source != null)
            {
                using var stream = new FileStream(actionPath!, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
                using var writer = new StreamWriter(stream, new UTF8Encoding(false));
                writer.Write(source);
                created = true;
            }
            File.WriteAllText(temporary, after, new UTF8Encoding(false));
            if (File.ReadAllText(configPath, Encoding.UTF8) != before)
                throw new IOException("Configuration changed while the dialog was open. Review it and try again.");
            File.Move(temporary, configPath, true);
            return actionPath;
        }
        catch
        {
            if (created && File.Exists(actionPath) && File.ReadAllText(actionPath, Encoding.UTF8) == source) File.Delete(actionPath);
            throw;
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    // Rename the public class and its constructor structurally, leaving strings and unrelated identifiers alone.
    public static string RenameTemplate(string source, string actionName)
    {
        var tree = CSharpSyntaxTree.ParseText(source);
        var root = tree.GetRoot();
        var classes = root.DescendantNodes().OfType<ClassDeclarationSyntax>().Where(c =>
            c.Modifiers.Any(SyntaxKind.PublicKeyword) && c.BaseList?.Types.Any(t =>
                t.Type.ToString() is "IWinOpsAction" or "WinOps.IWinOpsAction" or "global::WinOps.IWinOpsAction" or
                    "IWatchAction" or "WinOps.IWatchAction" or "global::WinOps.IWatchAction") == true).ToArray();
        if (classes.Length != 1) throw new FormatException("The template must contain exactly one public class implementing IWinOpsAction.");
        return new RenameClass(classes[0].Identifier.ValueText, actionName).Visit(root)!.ToFullString();
    }

    private sealed class RenameClass(string original, string replacement) : CSharpSyntaxRewriter
    {
        public override SyntaxToken VisitToken(SyntaxToken token)
            => token.IsKind(SyntaxKind.IdentifierToken) && token.ValueText == original
                ? SyntaxFactory.Identifier(token.LeadingTrivia, replacement, token.TrailingTrivia) : base.VisitToken(token);
    }
}
