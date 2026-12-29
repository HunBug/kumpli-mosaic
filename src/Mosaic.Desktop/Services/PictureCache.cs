using Avalonia.Media.Imaging;
using Mosaic.Contracts;

namespace Mosaic.Desktop.Services;

/// <summary>
/// Pictures from the server, kept on disk under the content hash so a grid opens fast the second time.
/// Only a few are fetched at once, so scrolling fast does not flood the server.
/// </summary>
public sealed class PictureCache(MosaicClient client, string cacheDir)
{
    private readonly SemaphoreSlim _slots = new(6);

    /// <summary>The picture, or null when it cannot be shown (the reason is in <paramref name="onProblem"/>).</summary>
    public async Task<Bitmap?> GetAsync(AssetDto asset, string size, Action<string>? onProblem = null, CancellationToken ct = default)
    {
        var file = Path.Combine(cacheDir, size, asset.Sha256[..2], asset.Sha256 + ".jpg");
        await _slots.WaitAsync(ct);
        try
        {
            if (!File.Exists(file))
            {
                var bytes = await client.ImageAsync(asset.Id, size, ct);
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                var temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
                await File.WriteAllBytesAsync(temp, bytes, ct);
                File.Move(temp, file, overwrite: true);
            }
            return await Task.Run(() => new Bitmap(file), ct);
        }
        catch (MosaicApiException e)
        {
            onProblem?.Invoke(e.Message);
            return null;
        }
        catch (Exception e) when (e is IOException or ArgumentException or InvalidOperationException)
        {
            // A damaged cache file: forget it, the next try fetches it again.
            try { File.Delete(file); } catch (IOException) { }
            onProblem?.Invoke("The picture could not be opened: " + e.Message);
            return null;
        }
        finally
        {
            _slots.Release();
        }
    }
}
