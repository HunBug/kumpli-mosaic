using Microsoft.Extensions.Options;

namespace Mosaic.Server.Archive;

/// <summary>
/// The only way the server turns a (root, relative path) pair into a real path. It refuses paths that
/// would leave the root, and it never offers a way to write.
/// </summary>
public sealed class ArchiveRoots
{
    private readonly Dictionary<string, string> _roots;

    public ArchiveRoots(IOptions<MosaicOptions> options)
    {
        _roots = options.Value.ArchiveRoots.ToDictionary(
            pair => pair.Key, pair => Path.GetFullPath(pair.Value), StringComparer.Ordinal);
    }

    public IReadOnlyCollection<string> Names => _roots.Keys;

    public bool TryGetFolder(string root, out string folder) => _roots.TryGetValue(root, out folder!);

    /// <summary>The full path of a file or folder below a root, or null when the root is unknown or the path leaves it.</summary>
    public string? Resolve(string root, string? relPath)
    {
        if (!_roots.TryGetValue(root, out var folder)) return null;
        if (string.IsNullOrEmpty(relPath)) return folder;
        var full = Path.GetFullPath(Path.Combine(folder, relPath));
        return full.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.Ordinal) ? full : null;
    }

    /// <summary>Opens an archive file for reading only. All archive reads go through here.</summary>
    public static FileStream OpenRead(string fullPath) =>
        new(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
}
