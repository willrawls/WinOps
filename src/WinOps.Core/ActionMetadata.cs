// Plain metadata shared by parsing/documentation; no action constructors or runtime services live here.
namespace WinOps;

public sealed record WatchSettings(string Path, TimeSpan Interval);

public enum ActionCategory { Window, Mouse, Keyboard, FileSystem, Common }
public enum ActionInputKind { None, Folder, File, FolderOrFile, FolderPair }
public sealed record ActionMetadata(string Name, string Description, ActionCategory Category, ActionInputKind Input, WatchSettings? Watch = null);

