// Pure MRU transformations: inputs/outputs are values; persistence belongs to the desktop adapter.
namespace WinOps;

public static class RecentPathHistory
{
    public const int Capacity = 10;
    public static string[] Clean(IEnumerable<string?>? paths) => (paths ?? [])
        .Where(path => !string.IsNullOrWhiteSpace(path) && Path.IsPathFullyQualified(path))
        .Select(path => path!).Distinct(StringComparer.OrdinalIgnoreCase).Take(Capacity).ToArray();

    public static string[] Add(IEnumerable<string?>? paths, string path)
        => Clean(new[] { path }.Concat(paths ?? []));

    // Clean before removing, preserving the existing adapter's behavior for overlong/corrupt stored lists.
    public static string[] Remove(IEnumerable<string?>? paths, string path)
        => Clean(paths).Where(value => !value.Equals(path, StringComparison.OrdinalIgnoreCase)).ToArray();
}
