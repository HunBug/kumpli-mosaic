using System.Security.Cryptography;

namespace Mosaic.TestKit;

public static class Fixtures
{
    /// <summary>The made-up archive in tests/fixtures/archive.</summary>
    public static string Archive { get; } = Path.Combine(RepoRoot(), "tests", "fixtures", "archive");

    public static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Mosaic.slnx"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Mosaic.slnx not found above " + AppContext.BaseDirectory);
    }

    public static string NewTempFolder(string purpose)
    {
        var path = Path.Combine(Path.GetTempPath(), "mosaic-tests", purpose + "-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(path);
        return path;
    }

    public static string CopyArchiveToTemp()
    {
        var target = NewTempFolder("archive");
        foreach (var file in Directory.EnumerateFiles(Archive, "*", SearchOption.AllDirectories))
        {
            var copy = Path.Combine(target, Path.GetRelativePath(Archive, file));
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            File.Copy(file, copy);
            File.SetLastWriteTimeUtc(copy, File.GetLastWriteTimeUtc(file));
        }
        return target;
    }

    /// <summary>Every file below a folder with its hash, size and change time: equal before and after means untouched.</summary>
    public static SortedDictionary<string, string> Fingerprint(string folder)
    {
        var result = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var entry in Directory.EnumerateFileSystemEntries(folder, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(folder, entry);
            if (Directory.Exists(entry))
            {
                result[rel + "/"] = "folder";
                continue;
            }
            var info = new FileInfo(entry);
            using var stream = File.OpenRead(entry);
            result[rel] = $"{Convert.ToHexStringLower(SHA256.HashData(stream))} {info.Length} {info.LastWriteTimeUtc.Ticks}";
        }
        return result;
    }
}
