using System.Text.Json;

namespace Mosaic.Desktop.Services;

/// <summary>
/// Where the server is. Read from ~/.config/mosaic/desktop.json when it exists; the environment
/// variables MOSAIC_SERVER, MOSAIC_TOKEN and MOSAIC_USER win over the file. User is the name written into
/// the facts made here; without one it is the name of the account on this machine.
/// </summary>
public sealed record DesktopSettings(string Server, string? Token, string CacheDir, string? User = null)
{
    private sealed record FileShape(string? Server, string? Token, string? CacheDir, string? User = null);

    public static DesktopSettings Load()
    {
        var file = new FileShape(null, null, null);
        var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "mosaic", "desktop.json");
        if (File.Exists(path))
            file = JsonSerializer.Deserialize<FileShape>(File.ReadAllText(path), JsonSerializerOptions.Web) ?? file;

        var cache = file.CacheDir ?? Path.Combine(
            Environment.GetEnvironmentVariable("XDG_CACHE_HOME") is { Length: > 0 } xdg
                ? xdg : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache"),
            "mosaic");
        return new DesktopSettings(
            Environment.GetEnvironmentVariable("MOSAIC_SERVER") ?? file.Server ?? "http://127.0.0.1:5270",
            Environment.GetEnvironmentVariable("MOSAIC_TOKEN") ?? file.Token,
            cache,
            Environment.GetEnvironmentVariable("MOSAIC_USER") ?? file.User);
    }
}
