namespace WinOps;

/// <summary>The filesystem boundary keeps recursive-copy decisions testable without disk or desktop APIs.</summary>
public interface ICopyFileSystem
{
    FileAttributes? Attributes(string path);
    IEnumerable<string> Children(string directory);
    long Length(string path);
    void CreateDirectory(string path);
    void CopyFile(string source, string destination, bool overwrite);
}

public sealed record CopyResult(int Copied, int Replaced, int Skipped);

/// <summary>Copies missing files and replaces only smaller destination files, preserving relative paths.</summary>
public static class RecursiveCopy
{
    public static CopyResult Run(string source, string destination, ICopyFileSystem files)
    {
        string Normalize(string path)
        {
            path = Environment.ExpandEnvironmentVariables(path);
            if (!Path.IsPathFullyQualified(path)) throw new ArgumentException("Source and destination must be absolute folder paths.");
            return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        }
        source = Normalize(source); destination = Normalize(destination);
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        bool Within(string parent, string child) => child.Equals(parent, comparison) || child.StartsWith(Path.EndsInDirectorySeparator(parent) ? parent : parent + Path.DirectorySeparatorChar, comparison);
        if (Within(source, destination) || Within(destination, source))
            throw new ArgumentException("Source and destination folders must not overlap.");
        // Reject links/junctions in either root's ancestry as well as during traversal.
        // Otherwise a destination junction could redirect writes outside the requested tree.
        void CheckAncestry(string path)
        {
            for (string? current = path; current != null; current = Path.GetDirectoryName(current))
                if (files.Attributes(current) is { } flags && (flags & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Symbolic links and junctions are not supported: " + current);
        }
        CheckAncestry(source); CheckAncestry(destination);
        if (files.Attributes(source) is not { } attributes || (attributes & FileAttributes.Directory) == 0)
            throw new DirectoryNotFoundException("Source folder does not exist: " + source);
        var copied = 0; var replaced = 0; var skipped = 0;
        var pending = new Stack<string>(); pending.Push(source);
        while (pending.TryPop(out var folder))
        {
            var targetFolder = Path.Combine(destination, Path.GetRelativePath(source, folder));
            CheckAncestry(targetFolder);
            files.CreateDirectory(targetFolder); // Includes missing parents and empty source directories.
            foreach (var item in files.Children(folder))
            {
                var flags = files.Attributes(item) ?? throw new IOException("Source item disappeared: " + item);
                if ((flags & FileAttributes.ReparsePoint) != 0) throw new IOException("Symbolic links and junctions are not supported: " + item);
                if ((flags & FileAttributes.Directory) != 0) { pending.Push(item); continue; }
                var target = Path.Combine(destination, Path.GetRelativePath(source, item));
                var targetFlags = files.Attributes(target);
                if (targetFlags is { } existing && (existing & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0)
                    throw new IOException("Destination is a link or directory, not a regular file: " + target);
                if (targetFlags != null && files.Length(target) >= files.Length(item)) { skipped++; continue; }
                files.CopyFile(item, target, overwrite: targetFlags != null);
                if (targetFlags == null) copied++; else replaced++;
            }
        }
        return new(copied, replaced, skipped);
    }
}
