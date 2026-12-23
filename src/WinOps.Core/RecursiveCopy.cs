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

/// <summary>One proposed relative path; directories are listed only when missing.</summary>
public sealed record CopyPreviewItem(string RelativePath, bool IsDirectory, bool Overwrite, long SizeBytes = 0);
public sealed record CopyPreview(string Source, string Destination, IReadOnlyList<CopyPreviewItem> Items);

/// <summary>Source bytes for checked files; folders contribute neither a file nor bytes.</summary>
public sealed record CopySelectionTotals(int FileCount, long SizeBytes)
{
    public static CopySelectionTotals From(IEnumerable<CopyPreviewItem> selected)
    {
        var count = 0; long bytes = 0;
        foreach (var item in selected.Where(x => !x.IsDirectory))
        { count++; bytes = checked(bytes + item.SizeBytes); }
        return new(count, bytes);
    }
}

public sealed record CopyResult(int Copied, int Replaced, int Skipped);

/// <summary>Copies missing files and replaces only smaller destination files, preserving relative paths.</summary>
public static class RecursiveCopy
{
    public static CopyResult Run(string source, string destination, ICopyFileSystem files, Func<CopyPreview, IReadOnlyList<string>?>? review = null)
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
        var proposed = new List<CopyPreviewItem>();
        var pending = new Stack<string>(); pending.Push(source);
        while (pending.TryPop(out var folder))
        {
            var targetFolder = Path.GetFullPath(Path.Combine(destination, Path.GetRelativePath(source, folder)));
            CheckAncestry(targetFolder);
            var folderFlags = files.Attributes(targetFolder);
            if (folderFlags != null && (folderFlags & FileAttributes.Directory) == 0)
                throw new IOException("Destination folder is a file: " + targetFolder);
            if (folderFlags == null) proposed.Add(new(Path.GetRelativePath(source, folder), true, false));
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
                proposed.Add(new(Path.GetRelativePath(source, item), false, targetFlags != null, files.Length(item)));
            }
        }
        // Enumeration and review are read-only. Cancel/timeout (null) must never create a destination.
        var preview = new CopyPreview(source, destination, proposed.OrderBy(x => x.RelativePath, StringComparer.OrdinalIgnoreCase).ToArray());
        var accepted = review == null ? preview.Items.Select(x => x.RelativePath).ToArray() : review(preview);
        if (accepted == null) return new(0, 0, skipped);
        var selected = accepted.ToHashSet(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        var excludedFolders = proposed.Where(x => x.IsDirectory && !selected.Contains(x.RelativePath)).Select(x => x.RelativePath).ToHashSet(selected.Comparer);
        bool Included(CopyPreviewItem item)
        {
            if (!selected.Contains(item.RelativePath) || excludedFolders.Contains(".")) return false;
            for (var parent = Path.GetDirectoryName(item.RelativePath); !string.IsNullOrEmpty(parent); parent = Path.GetDirectoryName(parent))
                if (excludedFolders.Contains(parent)) return false;
            return true;
        }
        foreach (var item in preview.Items.Where(Included))
        {
            var original = Path.GetFullPath(Path.Combine(source, item.RelativePath)); var target = Path.GetFullPath(Path.Combine(destination, item.RelativePath));
            // Recheck after the dialog: never follow a newly introduced junction or overwrite a file that grew.
            CheckAncestry(original); CheckAncestry(target);
            var sourceFlags = files.Attributes(original) ?? throw new IOException("Source item disappeared: " + original);
            if (((sourceFlags & FileAttributes.Directory) != 0) != item.IsDirectory) throw new IOException("Source item changed type: " + original);
            var targetFlags = files.Attributes(target);
            if (item.IsDirectory)
            {
                if (targetFlags != null && (targetFlags & FileAttributes.Directory) == 0) throw new IOException("Destination folder is a file: " + target);
                files.CreateDirectory(target); continue;
            }
            if (targetFlags != null && (targetFlags & FileAttributes.Directory) != 0) throw new IOException("Destination is a directory: " + target);
            if (targetFlags != null && files.Length(target) >= files.Length(original)) { skipped++; continue; }
            files.CreateDirectory(Path.GetDirectoryName(target)!);
            files.CopyFile(original, target, overwrite: targetFlags != null);
            if (targetFlags == null) copied++; else replaced++;
        }
        return new(copied, replaced, skipped);
    }
}
