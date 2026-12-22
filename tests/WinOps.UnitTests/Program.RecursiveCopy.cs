using WinOps;

internal static partial class Program
{
    private static void RecursiveCopyChecks()
    {
        Test("Action arguments preserve Windows paths, commas, quotes and equals", () =>
        {
            var call = ActionCall.Parse("CopyNewFilesToRight(C:\\Source,D:\\Destination)");
            Equal(call.Arguments[0], @"C:\Source"); Equal(call.Arguments[1], @"D:\Destination");
            var quoted = ActionCall.Parse("Copy(\"C:\\A,B=(old)\",\"D:\\A\"\"B\")");
            Equal(quoted.Arguments[0], @"C:\A,B=(old)"); Equal(quoted.Arguments[1], "D:\\A\"B");
            Equal(ActionCall.Parse(quoted.Text).Text, quoted.Text);
        });
        foreach (var text in new[] { "Copy(a,)", "Copy(,b)", "Copy(\"a)", "Copy(a", "../Copy(a,b)", "Copy(\"a\"oops,b)" })
            Test("Reject malformed action call " + text, () => Throws<FormatException>(() => ActionCall.Parse(text)));
        Test("Bindings round-trip arguments without treating equals in paths as separators", () =>
        {
            var binding = Configuration.Parse("Ctrl+Alt+K=Copy(C:\\A=B,D:\\Target)").Single();
            Equal(binding.ActionName, "Copy"); Equal(binding.Arguments[0], @"C:\A=B");
            Equal(Configuration.Parse(binding.ConfigLine).Single().Arguments[1], @"D:\Target");
            Equal(Configuration.Parse("=Copy(a,b)").Single().Arguments.Count, 2);
            Equal(Configuration.Parse("Ctrl+Alt+Equals=Copy(\"C:\\A=B\",\"D:\\(archive)\")").Single().Arguments[1], @"D:\(archive)");
            Equal(Configuration.Parse($"WatchFolder:{P("A (archive)")}=Copy(a,b)").Single().ActionName, "Copy");
        });
        Test("Recursive copy preserves hierarchy, creates empty folders and uses file sizes", () =>
        {
            var source = P("source"); var target = P("target"); var fs = new MemoryCopyFiles();
            fs.Directory(source); fs.Directory(Path.Combine(source, "nested")); fs.Directory(Path.Combine(source, "empty"));
            fs.File(Path.Combine(source, "nested", "missing"), 10); fs.File(Path.Combine(source, "small"), 20);
            fs.File(Path.Combine(source, "equal"), 30); fs.File(Path.Combine(source, "larger"), 40);
            fs.File(Path.Combine(target, "small"), 5); fs.File(Path.Combine(target, "equal"), 30); fs.File(Path.Combine(target, "larger"), 50);
            fs.File(Path.Combine(target, "destination-only"), 100);
            Equal(RecursiveCopy.Run(source, target, fs), new CopyResult(1, 1, 2));
            Equal(fs.Length(Path.Combine(target, "nested", "missing")), 10L);
            Equal(fs.Length(Path.Combine(target, "small")), 20L); Equal(fs.Length(Path.Combine(target, "larger")), 50L);
            Equal(fs.Length(Path.Combine(target, "destination-only")), 100L);
            Equal(fs.Attributes(Path.Combine(target, "empty")), (FileAttributes?)FileAttributes.Directory);
            Equal(RecursiveCopy.Run(source, target, fs), new CopyResult(0, 0, 4));
        });
        Test("Copy rejects overlapping, relative and missing source folders before writing", () =>
        {
            var fs = new MemoryCopyFiles(); var source = P("source"); fs.Directory(source);
            Throws<ArgumentException>(() => RecursiveCopy.Run(source, source, fs));
            Throws<ArgumentException>(() => RecursiveCopy.Run(source, Path.Combine(source, "child"), fs));
            Throws<ArgumentException>(() => RecursiveCopy.Run(source, Root, fs));
            Throws<ArgumentException>(() => RecursiveCopy.Run("relative", P("out"), fs));
            Throws<DirectoryNotFoundException>(() => RecursiveCopy.Run(P("missing"), P("out"), fs));
        });
        Test("Copy rejects source links, destination links and directory/file collisions", () =>
        {
            var source = P("source"); var target = P("target"); var fs = new MemoryCopyFiles(); fs.Directory(source);
            fs.Nodes[Path.Combine(source, "link")] = (FileAttributes.ReparsePoint, 0);
            Throws<IOException>(() => RecursiveCopy.Run(source, target, fs)); fs.Nodes.Remove(Path.Combine(source, "link"));
            fs.File(Path.Combine(source, "a"), 10); fs.Nodes[target] = (FileAttributes.Directory | FileAttributes.ReparsePoint, 0);
            Throws<IOException>(() => RecursiveCopy.Run(source, target, fs)); fs.Directory(target); fs.Directory(Path.Combine(target, "a"));
            Throws<IOException>(() => RecursiveCopy.Run(source, target, fs));
        });
        Test("Copy failures propagate to the host instead of reporting success", () =>
        {
            var fs = new MemoryCopyFiles { FailCopy = true }; fs.Directory(P("source")); fs.File(P("source/file"), 1);
            Throws<IOException>(() => RecursiveCopy.Run(P("source"), P("target"), fs), "Simulated");
        });
    }

    // In-memory fake: production traversal/size/overwrite logic runs unchanged; no disk, hooks or helpers.
    private sealed class MemoryCopyFiles : ICopyFileSystem
    {
        public Dictionary<string, (FileAttributes Flags, long Size)> Nodes { get; } = new();
        public bool FailCopy { get; init; }
        public void Directory(string path) => Nodes[path] = (FileAttributes.Directory, 0);
        public void File(string path, long size) => Nodes[path] = (FileAttributes.Normal, size);
        public FileAttributes? Attributes(string path) => Nodes.TryGetValue(path, out var entry) ? entry.Flags : null;
        public long Length(string path) => Nodes[path].Size;
        public IEnumerable<string> Children(string path) => Nodes.Keys.Where(key => Path.GetDirectoryName(key) == path).ToArray();
        public void CreateDirectory(string path) => Directory(Path.GetFullPath(path));
        public void CopyFile(string source, string destination, bool overwrite)
        {
            if (FailCopy) throw new IOException("Simulated filesystem failure");
            if (!overwrite && Nodes.ContainsKey(destination)) throw new IOException("Already exists");
            File(destination, Length(source));
        }
    }
}
