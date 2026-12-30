using System.Globalization;
using System.Collections.Concurrent;
using Dapper;
using Microsoft.Extensions.Options;
using Mosaic.Contracts;
using Mosaic.Core;
using Npgsql;

namespace Mosaic.Server.Archive;

public sealed class ImageUnavailableException(string message) : Exception(message);

/// <summary>
/// Gives an upright JPEG of an asset in one of the known sizes. Made on first request and kept in the
/// derived folder under the content hash, so it is made once per file however many paths it has.
/// </summary>
public sealed class ImageStore(NpgsqlDataSource db, ArchiveRoots roots, IOptions<MosaicOptions> options, ILogger<ImageStore> logger)
{
    private static readonly Dictionary<string, int> LongestSide = new(StringComparer.Ordinal)
    {
        [ImageSize.Thumb] = 320, [ImageSize.View] = 1600, [ImageSize.Work] = 2048,
    };

    private readonly string _folder = Path.Combine(Path.GetFullPath(options.Value.DerivedDir), "images");
    private readonly ConcurrentDictionary<string, Lazy<Task<string>>> _inProgress = new();
    private readonly SemaphoreSlim _slots = new(Math.Max(1, Environment.ProcessorCount / 2));

    /// <summary>Side of a crop in pixels, and how much wider than the box it is cut.</summary>
    public const int CropSide = 192;
    public const double CropRoom = 1.6;

    public static bool IsKnownSize(string size) => LongestSide.ContainsKey(size);

    /// <summary>The path of the JPEG. Throws <see cref="ImageUnavailableException"/> with a reason a person can read.</summary>
    public async Task<string?> GetAsync(long assetId, string size, CancellationToken ct)
    {
        await using var conn = await db.OpenConnectionAsync(ct);
        var asset = await conn.QuerySingleOrDefaultAsync<(string Sha256, string MediaType)?>(new CommandDefinition(
            "select sha256, media_type from asset where id = @assetId", new { assetId }, cancellationToken: ct));
        if (asset is not { } found) return null;
        if (found.MediaType != MediaType.Photo)
            throw new ImageUnavailableException($"No picture can be made of a {found.MediaType} file yet.");

        var target = Path.Combine(_folder, size, found.Sha256[..2], found.Sha256 + ".jpg");
        if (File.Exists(target)) return target;

        var source = await FindSourceAsync(conn, assetId, ct)
            ?? throw new ImageUnavailableException("The original file cannot be reached at any of its known paths.");

        // Many requests for the same picture share one piece of work.
        var work = _inProgress.GetOrAdd(target, _ => new Lazy<Task<string>>(() => MakeAsync(assetId, source, target, LongestSide[size])));
        try
        {
            return await work.Value.WaitAsync(ct);
        }
        finally
        {
            if (work.Value.IsCompleted) _inProgress.TryRemove(target, out _);
        }
    }

    /// <summary>
    /// A small square JPEG around a box of the picture, with some room around it so a face is seen with
    /// its hair and chin. Made on first request and kept, like the sizes.
    /// </summary>
    public async Task<string?> CropAsync(long assetId, Box box, CancellationToken ct)
    {
        if (await GetAsync(assetId, ImageSize.Work, ct) is not { } whole) return null;
        var sha = Path.GetFileNameWithoutExtension(whole);
        var name = string.Create(CultureInfo.InvariantCulture, $"{sha}-{box.X:0.0000}_{box.Y:0.0000}_{box.Width:0.0000}_{box.Height:0.0000}.jpg");
        var target = Path.Combine(_folder, "crops", sha[..2], name);
        if (File.Exists(target)) return target;

        await _slots.WaitAsync(ct);
        try
        {
            return await Task.Run(() =>
            {
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                var temp = target + "." + Guid.NewGuid().ToString("N") + ".tmp.jpg";
                try
                {
                    using var image = NetVips.Image.NewFromFile(whole, access: NetVips.Enums.Access.Random);
                    var side = Math.Min(Math.Min(image.Width, image.Height),
                        Math.Max(8, (int)Math.Round(Math.Max(box.Width * image.Width, box.Height * image.Height) * CropRoom)));
                    var left = Math.Clamp((int)Math.Round((box.X + box.Width / 2) * image.Width - side / 2.0), 0, image.Width - side);
                    var top = Math.Clamp((int)Math.Round((box.Y + box.Height / 2) * image.Height - side / 2.0), 0, image.Height - side);
                    using var cut = image.Crop(left, top, side, side);
                    using var small = cut.Resize((double)CropSide / side);
                    small.Jpegsave(temp, q: 85, keep: NetVips.Enums.ForeignKeep.None);
                    File.Move(temp, target, overwrite: true);
                    return target;
                }
                catch (NetVips.VipsException e)
                {
                    logger.LogWarning("No crop for asset {AssetId}: {Reason}", assetId, e.Message.Trim());
                    throw new ImageUnavailableException("The picture cannot be decoded.");
                }
                finally
                {
                    File.Delete(temp);
                }
            }, ct);
        }
        finally
        {
            _slots.Release();
        }
    }

    /// <summary>The first path of the asset that exists right now.</summary>
    public async Task<string?> FindSourceAsync(NpgsqlConnection conn, long assetId, CancellationToken ct)
    {
        var paths = await conn.QueryAsync<(string Root, string RelPath)>(new CommandDefinition(
            "select root, rel_path from asset_path where asset_id = @assetId order by missing_since nulls first, id",
            new { assetId }, cancellationToken: ct));
        foreach (var (root, relPath) in paths)
            if (roots.Resolve(root, relPath) is { } full && File.Exists(full))
                return full;
        return null;
    }

    private async Task<string> MakeAsync(long assetId, string source, string target, int longestSide)
    {
        await _slots.WaitAsync();
        try
        {
            return await Task.Run(() =>
            {
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                var temp = target + "." + Guid.NewGuid().ToString("N") + ".tmp.jpg";
                try
                {
                    // Thumbnail turns the picture upright and never makes it larger.
                    using var image = NetVips.Image.Thumbnail(source, longestSide, height: longestSide, size: NetVips.Enums.Size.Down);
                    image.Jpegsave(temp, q: 85, keep: NetVips.Enums.ForeignKeep.None);
                    File.Move(temp, target, overwrite: true);
                    return target;
                }
                catch (NetVips.VipsException e)
                {
                    logger.LogWarning("No picture for asset {AssetId}: {Reason}", assetId, e.Message.Trim());
                    throw new ImageUnavailableException("The picture cannot be decoded.");
                }
                finally
                {
                    File.Delete(temp);
                }
            });
        }
        finally
        {
            _slots.Release();
        }
    }
}
