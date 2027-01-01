using System.Globalization;
using Avalonia.Media.Imaging;
using Mosaic.Contracts;

namespace Mosaic.Desktop.Services;

/// <summary>
/// Pictures from the server, kept on disk under the content hash so a grid opens fast the second time.
/// Only a few are fetched at once, so scrolling fast does not flood the server. The large picture has a lane
/// of its own and never waits behind thumbnails; among thumbnails the one asked for last goes first, because
/// that is the one on screen now (what was scrolled past waits). A picture already on disk waits for nothing.
/// </summary>
public sealed class PictureCache(MosaicClient client, string cacheDir)
{
    private readonly Lane _small = new(6);
    private readonly Lane _large = new(2);

    /// <summary>A few fetches at a time; of those waiting, the newest goes first.</summary>
    private sealed class Lane(int atOnce)
    {
        private readonly object _gate = new();
        private readonly Stack<TaskCompletionSource> _waiting = new();
        private int _free = atOnce;

        public Task EnterAsync()
        {
            lock (_gate)
            {
                if (_free > 0)
                {
                    _free--;
                    return Task.CompletedTask;
                }
                var turn = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                _waiting.Push(turn);
                return turn.Task;
            }
        }

        public void Leave()
        {
            lock (_gate)
            {
                if (_waiting.TryPop(out var next)) next.SetResult();   // the place goes straight to the newest waiter
                else _free++;
            }
        }
    }

    /// <summary>The picture, or null when it cannot be shown (the reason is in <paramref name="onProblem"/>).</summary>
    public Task<Bitmap?> GetAsync(AssetDto asset, string size, Action<string>? onProblem = null, CancellationToken ct = default) =>
        LoadAsync(Path.Combine(cacheDir, size, asset.Sha256[..2], asset.Sha256 + ".jpg"),
            () => client.ImageAsync(asset.Id, size, ct), onProblem, size == ImageSize.Thumb ? _small : _large, ct);

    /// <summary>A small square around a box of the picture (a face with some room around it).</summary>
    public Task<Bitmap?> GetCropAsync(AssetDto asset, IReadOnlyList<double> box, Action<string>? onProblem = null, CancellationToken ct = default)
    {
        var name = string.Join('_', box.Select(value => value.ToString("0.0000", CultureInfo.InvariantCulture)));
        return LoadAsync(Path.Combine(cacheDir, "crops", asset.Sha256[..2], $"{asset.Sha256}-{name}.jpg"),
            () => client.CropAsync(asset.Id, box, ct), onProblem, _small, ct);
    }

    private async Task<Bitmap?> LoadAsync(string file, Func<Task<byte[]>> fetch, Action<string>? onProblem, Lane lane, CancellationToken ct)
    {
        try
        {
            if (!File.Exists(file))
            {
                await lane.EnterAsync();
                try
                {
                    var bytes = await fetch();
                    Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                    var temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
                    await File.WriteAllBytesAsync(temp, bytes, ct);
                    File.Move(temp, file, overwrite: true);
                }
                finally
                {
                    lane.Leave();
                }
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
    }
}
