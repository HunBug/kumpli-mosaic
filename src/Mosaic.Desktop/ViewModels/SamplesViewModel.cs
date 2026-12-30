using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Mosaic.Contracts;
using Mosaic.Desktop.Controls;
using Mosaic.Desktop.Services;

namespace Mosaic.Desktop.ViewModels;

/// <summary>The Samples place: scan a folder, make a sample of it, look at a sample as a grid.</summary>
public sealed partial class SamplesViewModel(MosaicClient client, PictureCache pictures) : ViewModelBase
{
    public override IReadOnlyList<Tip> Tips { get; } =
    [
        new("Click a picture", "open it large"),
        new("→ / Space", "next picture"),
        new("← / Backspace", "previous picture"),
        new("Esc", "close the large picture"),
        .. PictureLook.Tips,
    ];

    public const double TileSize = 168;
    private const int PageSize = 1000;

    private List<AssetTileViewModel> _tiles = [];
    private int _columns = 5;
    private CancellationTokenSource? _loading;

    public ObservableCollection<SampleDto> Samples { get; } = [];
    public ObservableCollection<string> Roots { get; } = [];

    [ObservableProperty]
    public partial SampleDto? SelectedSample { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<TileRow> Rows { get; set; } = [];

    [ObservableProperty]
    public partial string GridTitle { get; set; } = "Pick a sample on the left, or make one.";

    [ObservableProperty]
    public partial string? Error { get; set; }

    // The "new sample" form.
    [ObservableProperty]
    public partial string? SelectedRoot { get; set; }

    [ObservableProperty]
    public partial string Folder { get; set; } = "";

    [ObservableProperty]
    public partial string NewName { get; set; } = "";

    [ObservableProperty]
    public partial string RandomCount { get; set; } = "";

    [ObservableProperty]
    public partial bool PhotosOnly { get; set; } = true;

    [ObservableProperty]
    public partial string? ScanStatus { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ScanCommand), nameof(CreateSampleCommand))]
    public partial bool IsBusy { get; set; }

    // The large view of one picture.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsViewing), nameof(ViewedTitle))]
    public partial AssetTileViewModel? Viewed { get; set; }

    public bool IsViewing => Viewed is not null;

    /// <summary>The large picture of <see cref="Viewed"/>. Fetched once per picture, when it is opened.</summary>
    [ObservableProperty]
    public partial Task<Bitmap?>? ViewedPicture { get; set; }

    /// <summary>The faces of the large picture: what a person said (solid, with the name), and where nobody
    /// said anything the guesses of the run the views use (dashed).</summary>
    [ObservableProperty]
    public partial IReadOnlyList<BoxMark> ViewedBoxes { get; set; } = [];

    partial void OnViewedChanged(AssetTileViewModel? value)
    {
        ViewedPicture = value is null ? null : pictures.GetAsync(value.Asset, ImageSize.View, problem => Error = problem);
        ViewedBoxes = [];
        if (value is not null) _ = ShowSeenAsync(value);
    }

    private async Task ShowSeenAsync(AssetTileViewModel tile)
    {
        try
        {
            var seen = await client.SeenAsync(tile.Asset.Id);
            if (!ReferenceEquals(Viewed, tile)) return;
            ViewedBoxes = [.. seen.Where(item => item.Region.Box is { Count: 4 }).Select(item => new BoxMark(
                item.Region.Box![0], item.Region.Box[1], item.Region.Box[2], item.Region.Box[3],
                item.Person?.Person?.Name ?? (item.Judgement is null ? "?" : null), Verified: item.Judgement is not null))];
        }
        catch (MosaicApiException)
        {
            // The picture is still worth showing without its boxes.
        }
    }

    public string ViewedTitle => Viewed is { } tile
        ? $"{_tiles.IndexOf(tile) + 1} of {_tiles.Count}   {tile.Asset.FileName}   {tile.Caption} (from {tile.Asset.BestDateSource ?? "nothing"})"
        : "";

    public async Task LoadAsync()
    {
        await GuardAsync(async () =>
        {
            var roots = await client.RootsAsync();
            Roots.Clear();
            foreach (var root in roots) Roots.Add(root.Name);
            SelectedRoot ??= Roots.FirstOrDefault();
            await ReloadSamplesAsync(null);
        });
    }

    private async Task ReloadSamplesAsync(long? select)
    {
        var samples = await client.SamplesAsync();
        Samples.Clear();
        foreach (var sample in samples) Samples.Add(sample);
        if (select is not null) SelectedSample = Samples.FirstOrDefault(s => s.Id == select);
    }

    partial void OnSelectedSampleChanged(SampleDto? value) => _ = ShowSampleAsync(value);

    private async Task ShowSampleAsync(SampleDto? sample)
    {
        _loading?.Cancel();
        var loading = _loading = new CancellationTokenSource();
        Viewed = null;
        _tiles = [];
        RebuildRows();
        if (sample is null)
        {
            GridTitle = "Pick a sample on the left, or make one.";
            return;
        }

        GridTitle = $"{sample.Name}: loading…";
        await GuardAsync(async () =>
        {
            var tiles = new List<AssetTileViewModel>(sample.AssetCount);
            while (true)
            {
                var page = await client.SampleAssetsAsync(sample.Id, tiles.Count, PageSize, loading.Token);
                tiles.AddRange(page.Items.Select(asset => new AssetTileViewModel(asset, pictures, tile => Viewed = tile)));
                if (page.Items.Count == 0 || tiles.Count >= page.Total) break;
            }
            if (loading.IsCancellationRequested) return;
            _tiles = tiles;
            RebuildRows();
            GridTitle = $"{sample.Name}: {tiles.Count} files   ({sample.Description})";
        });
    }

    /// <summary>Called by the view when the grid's width changes.</summary>
    public void SetGridWidth(double width)
    {
        var columns = Math.Max(1, (int)(width / TileSize));
        if (columns == _columns) return;
        _columns = columns;
        RebuildRows();
    }

    private void RebuildRows() => Rows = [.. _tiles.Chunk(_columns).Select(chunk => new TileRow(chunk))];

    private bool NotBusy() => !IsBusy;

    [RelayCommand(CanExecute = nameof(NotBusy))]
    private async Task ScanAsync()
    {
        if (SelectedRoot is not { } root) return;
        IsBusy = true;
        try
        {
            await GuardAsync(async () =>
            {
                var scan = await client.StartScanAsync(root, Folder.Trim());
                while (scan.State is ScanState.Waiting or ScanState.Running)
                {
                    ScanStatus = $"Scanning… {scan.FilesSeen} files seen, {scan.FilesNew} new";
                    await Task.Delay(400);
                    scan = await client.ScanAsync(scan.Id);
                }
                ScanStatus = scan.State == ScanState.Done
                    ? $"Scan done: {scan.FilesSeen} files, {scan.FilesNew} new, {scan.FilesUnchanged} unchanged, {scan.FilesFailed} failed, {scan.PathsMissing} gone."
                    : $"Scan failed: {scan.Error}";
            });
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(NotBusy))]
    private async Task CreateSampleAsync()
    {
        if (SelectedRoot is not { } root) return;
        int? count = null;
        if (RandomCount.Trim().Length > 0)
        {
            if (!int.TryParse(RandomCount.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) || parsed < 1)
            {
                Error = "The random pick must be a whole number, 1 or more. Leave it empty to take everything.";
                return;
            }
            count = parsed;
        }
        var folder = Folder.Trim();
        var name = NewName.Trim().Length > 0 ? NewName.Trim()
            : (folder.Length > 0 ? folder : root) + (count is null ? "" : $" (random {count})");

        await GuardAsync(async () =>
        {
            var sample = await client.CreateSampleAsync(new CreateSampleRequest(
                name, root, folder.Length > 0 ? folder : null, PhotosOnly ? "photo" : null, count));
            NewName = "";
            await ReloadSamplesAsync(sample.Id);
        });
    }

    [RelayCommand]
    private async Task DeleteSampleAsync()
    {
        if (SelectedSample is not { } sample) return;
        await GuardAsync(async () =>
        {
            await client.DeleteSampleAsync(sample.Id);
            SelectedSample = null;
            await ReloadSamplesAsync(null);
        });
    }

    [RelayCommand]
    private void CloseViewer() => Viewed = null;

    [RelayCommand]
    private void Step(string direction)
    {
        if (Viewed is null) return;
        var index = _tiles.IndexOf(Viewed) + (direction == "next" ? 1 : -1);
        if (index >= 0 && index < _tiles.Count) Viewed = _tiles[index];
    }

    [RelayCommand]
    private void DismissError() => Error = null;

    /// <summary>Runs something that talks to the server; a failure is shown, never swallowed.</summary>
    private async Task GuardAsync(Func<Task> action)
    {
        try
        {
            Error = null;
            await action();
        }
        catch (MosaicApiException e)
        {
            Error = e.Message;
        }
        catch (OperationCanceledException)
        {
            // The user moved on to something else.
        }
    }
}
