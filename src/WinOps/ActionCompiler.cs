// Compiles one independent action into a collectible assembly, validates its contract, and prepares atomic reload snapshots.
// Rejected reloads must leave the last working assemblies and bindings active.
using System.Reflection;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace WinOps;

public sealed class CompiledAction : IDisposable
{
    private readonly AssemblyLoadContext _loadContext;
    private readonly Type _type;
    public string Fingerprint { get; }
    public ActionMetadata Metadata { get; }
    internal CompiledAction(AssemblyLoadContext context, Type type, string fingerprint, ActionMetadata metadata)
        => (_loadContext, _type, Fingerprint, Metadata) = (context, type, fingerprint, metadata);

    public void Execute(ActionContext context)
        => ((IWinOpsAction)Activator.CreateInstance(_type)!).Execute(context);

    // Unload is deferred by the CLR while an executing action still holds a reference.
    public void Dispose() => _loadContext.Unload();
}

public sealed class ActionCompiler
{
    private static readonly Lazy<MetadataReference[]> References = new(() =>
        ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? throw new InvalidOperationException("Runtime reference list unavailable."))
        .Split(Path.PathSeparator).Append(typeof(IWinOpsAction).Assembly.Location).Append(typeof(Hotkey).Assembly.Location).Append(typeof(WinOps.Extras.MouseRecorder).Assembly.Location)
        .Distinct(StringComparer.OrdinalIgnoreCase).Select(path => MetadataReference.CreateFromFile(path)).ToArray());

    // Detect source changes using content rather than timestamps, which can be unreliable during editor replacement saves.
    public static string Fingerprint(string source) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(source)));

    // Compile and inspect in isolation; publish the new assembly only after every contract check succeeds.
    public CompiledAction Compile(string path, string source)
    {
        var name = Path.GetFileNameWithoutExtension(path);
        var tree = CSharpSyntaxTree.ParseText(source, path: path, encoding: Encoding.UTF8);
        var compilation = CSharpCompilation.Create($"WinOpsAction_{name}_{Guid.NewGuid():N}", [tree], References.Value,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, optimizationLevel: OptimizationLevel.Release));
        using var pe = new MemoryStream();
        using var pdb = new MemoryStream();
        var result = compilation.Emit(pe, pdb, options: new Microsoft.CodeAnalysis.Emit.EmitOptions(
            debugInformationFormat: Microsoft.CodeAnalysis.Emit.DebugInformationFormat.PortablePdb));
        if (!result.Success)
            throw new InvalidOperationException(string.Join(Environment.NewLine,
                result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.ToString())));
        var context = new ActionLoadContext();
        try
        {
            pe.Position = pdb.Position = 0;
            var assembly = context.LoadFromStream(pe, pdb);
            var matches = assembly.GetTypes().Where(t => t.Name == name && t.IsPublic && !t.IsAbstract &&
                !t.ContainsGenericParameters && typeof(IWinOpsAction).IsAssignableFrom(t) && t.GetConstructor(Type.EmptyTypes) != null).ToArray();
            if (matches.Length != 1)
                throw new InvalidOperationException($"{path}: expected exactly one public nonabstract class '{name}' implementing IWinOpsAction with a public parameterless constructor.");
            var type = matches[0];
            var property = type.GetProperty(nameof(IWinOpsAction.Description));
            if (property?.GetMethod?.IsPublic != true || property.SetMethod?.IsPublic == true)
                throw new InvalidOperationException($"{path}: Description must be a public read-only string property (no public setter).");
            var instance = (IWinOpsAction)Activator.CreateInstance(type)!;
            if (string.IsNullOrWhiteSpace(instance.Description))
                throw new InvalidOperationException($"{path}: Description must not be empty.");
            if (!Enum.IsDefined(instance.Category) || !Enum.IsDefined(instance.Input))
                throw new InvalidOperationException($"{path}: invalid action category or input kind.");
            WatchSettings? watch = null;
            if (instance is IWatchAction watcher)
            {
                if (!Path.IsPathFullyQualified(Environment.ExpandEnvironmentVariables(watcher.WatchPath)))
                    throw new InvalidOperationException($"{path}: WatchPath must expand to an absolute path.");
                if (watcher.WatchInterval < TimeSpan.Zero || watcher.WatchInterval >= TimeSpan.FromHours(1000))
                    throw new InvalidOperationException($"{path}: WatchInterval must be between zero and 999:59:59.");
                if (watcher.WatchInterval.Ticks % TimeSpan.TicksPerSecond != 0)
                    throw new InvalidOperationException($"{path}: WatchInterval must use whole seconds.");
                watch = new WatchSettings(watcher.WatchPath, watcher.WatchInterval);
            }
            var parameters = instance.Parameters?.ToArray() ?? throw new InvalidOperationException($"{path}: Parameters cannot be null.");
            if (parameters.Any(p => p == null || string.IsNullOrWhiteSpace(p.Name) || p.Input is not (ActionInputKind.None or ActionInputKind.File or ActionInputKind.Folder)) ||
                parameters.Select(p => p.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != parameters.Length)
                throw new InvalidOperationException($"{path}: parameter names must be nonempty/unique and inputs must be None, File or Folder.");
            var metadata = new ActionMetadata(name, instance.Description.Trim(), instance.Category, instance.Input, watch) { Parameters = Array.AsReadOnly(parameters) };
            return new CompiledAction(context, type, Fingerprint(source), metadata);
        }
        catch { context.Unload(); throw; }
    }

    private sealed class ActionLoadContext() : AssemblyLoadContext(isCollectible: true)
    {
        protected override Assembly? Load(AssemblyName name)
            => name.Name == typeof(IWinOpsAction).Assembly.GetName().Name ? typeof(IWinOpsAction).Assembly
                : name.Name == typeof(Hotkey).Assembly.GetName().Name ? typeof(Hotkey).Assembly
                : name.Name == typeof(WinOps.Extras.MouseRecorder).Assembly.GetName().Name ? typeof(WinOps.Extras.MouseRecorder).Assembly : null;
    }
}

/// <summary>A prepared reload owns new assemblies until it is committed; rejected reloads leave the active snapshot intact.</summary>
public sealed class PreparedReload : IDisposable
{
    private readonly List<CompiledAction> _created = [];
    public Dictionary<string, CompiledAction> Actions { get; } = new(StringComparer.Ordinal);
    public IReadOnlyList<Binding> Bindings { get; private set; } = [];
    public int ChangedCount => _created.Count;
    private bool _committed;

    // Build a candidate snapshot off the UI thread. Collect all file/config errors so the user can fix them together.
    public static PreparedReload Prepare(string directory, IReadOnlyDictionary<string, CompiledAction> current, string? configuration = null)
    {
        var result = new PreparedReload();
        try
        {
            var errors = new List<string>();
            try { result.Bindings = ActionFiles.ReadBindings(directory, configuration ?? File.ReadAllText(Path.Combine(directory, "WinOps.config"), Encoding.UTF8)); }
            catch (Exception ex) { errors.Add($"Loading configuration: {ErrorText.Message(ex)}"); }
            var files = Directory.GetFiles(Path.Combine(directory, "Actions"), "*.cs");
            foreach (var file in files.Order(StringComparer.OrdinalIgnoreCase))
            {
                var name = Path.GetFileNameWithoutExtension(file);
                try
                {
                    var source = File.ReadAllText(file, Encoding.UTF8);
                    if (current.TryGetValue(name, out var old) && old.Fingerprint == ActionCompiler.Fingerprint(source))
                        result.Actions.Add(name, old);
                    else
                    {
                        var action = new ActionCompiler().Compile(file, source);
                        result._created.Add(action);
                        result.Actions.Add(name, action);
                    }
                }
                catch (Exception ex) { errors.Add($"Loading action '{name}' ({Path.GetFileName(file)}): {ErrorText.Message(ex)}"); }
            }
            result.Bindings = result.Bindings.Select(binding =>
            {
                try
                {
                    if (binding.Kind is TriggerKind.WatchFile or TriggerKind.WatchFolder && result.Actions.TryGetValue(binding.ActionName, out var action) && action.Metadata.Watch is { } settings)
                        return binding with { Text = settings.Path, Path = Path.GetFullPath(Environment.ExpandEnvironmentVariables(settings.Path)) };
                }
                catch (Exception ex) { errors.Add(ErrorText.ConfigLine(binding.SourceLine, binding.ActionName, $"Resolving watch settings: {ErrorText.Message(ex)}")); }
                return binding;
            }).ToArray();
            var watchKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var binding in result.Bindings)
            {
                if (binding.Kind is TriggerKind.WatchFile or TriggerKind.WatchFolder && !watchKeys.Add($"{binding.Kind}:{binding.Path}"))
                    errors.Add(ErrorText.ConfigLine(binding.SourceLine, binding.ActionName, $"Duplicate resolved watch path: {binding.Path}"));
                if (!result.Actions.ContainsKey(binding.ActionName))
                    errors.Add(ErrorText.ConfigLine(binding.SourceLine, binding.ActionName, $"Action '{binding.ActionName}' ({(binding.HasTrigger ? binding.Text : "unbound declaration")}) is missing or invalid. Expected Actions\\{binding.ActionName}.cs (case-sensitive class name)."));
                else if (binding.Kind is TriggerKind.WatchFolder or TriggerKind.WatchFile)
                {
                    var input = result.Actions[binding.ActionName].Metadata.Input;
                    if ((binding.Kind is TriggerKind.WatchFolder or TriggerKind.WatchFile && input == ActionInputKind.FolderPair) ||
                        (binding.Kind == TriggerKind.WatchFolder && input == ActionInputKind.File) ||
                        (binding.Kind == TriggerKind.WatchFile && input == ActionInputKind.Folder))
                        errors.Add(ErrorText.ConfigLine(binding.SourceLine, binding.ActionName, $"Action '{binding.ActionName}' requires {input} input, which does not match '{binding.Kind}'."));
                }
                if (binding.Kind == TriggerKind.WatchFolder && !Directory.Exists(binding.Path))
                    errors.Add(ErrorText.ConfigLine(binding.SourceLine, binding.ActionName, $"Watch folder does not exist: {binding.Path}"));
                if (binding.Kind == TriggerKind.WatchFile && !File.Exists(binding.Path))
                    errors.Add(ErrorText.ConfigLine(binding.SourceLine, binding.ActionName, $"Watch file does not exist: {binding.Path}"));
            }
            if (errors.Count != 0) throw new InvalidOperationException(string.Join(Environment.NewLine, errors));
            return result;
        }
        catch { result.Dispose(); throw; }
    }

    // Transfer ownership of new assemblies, then release only versions absent from the committed snapshot.
    public void Commit(IReadOnlyDictionary<string, CompiledAction> previous)
    {
        _committed = true;
        foreach (var (name, action) in previous)
            if (!Actions.TryGetValue(name, out var next) || !ReferenceEquals(action, next)) action.Dispose();
    }

    public void Dispose()
    {
        if (!_committed) foreach (var action in _created) action.Dispose();
    }
}
