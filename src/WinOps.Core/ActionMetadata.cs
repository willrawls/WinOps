// Plain metadata shared by parsing/documentation; no action constructors or runtime services live here.
namespace WinOps;

public sealed record WatchSettings(string Path, TimeSpan Interval);

public enum ActionCategory { Window, Mouse, Keyboard, FileSystem, Common }
public enum ActionInputKind { None, Folder, File, FolderOrFile, FolderPair }
/// <summary>Literal positional argument; None means text. File/Folder adds browsing and path validation.</summary>
public sealed record ActionParameter(string Name, ActionInputKind Input = ActionInputKind.None, bool MustExist = false, string? DefaultValue = null);
public sealed record ActionMetadata(string Name, string Description, ActionCategory Category, ActionInputKind Input, WatchSettings? Watch = null)
{
    public IReadOnlyList<ActionParameter> Parameters { get; init; } = [];
}

