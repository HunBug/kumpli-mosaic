using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Mosaic.Contracts;
using Mosaic.Desktop.Controls;
using Mosaic.Desktop.Services;

namespace Mosaic.Desktop.ViewModels;

/// <summary>The Results place: the pictures of a run's sample with what the run found drawn on them, also while it runs.</summary>
/// <summary>A label a run gave, to show only the files that carry it. No label: every file.</summary>
public sealed record LabelChoice(string? Label, int Files)
{
    public string Title => Label is null ? "(every label)" : $"{Label}  ({Files})";
}

public sealed partial class ResultsViewModel(MosaicClient client, PictureCache pictures) : ViewModelBase, IPlace
{
    public override IReadOnlyList<Tip> Tips { get; } =
    [
        new("Click a picture", "open it large"),
        new("→ / Space", "next picture"),
        new("← / Backspace", "previous picture"),
        new("Esc", "close the large picture"),
        new("Label", "only the files a tool gave that label (a body part seen, a level); the tools that give labels list them here"),
        .. PictureLook.Tips,
    ];

    private const int PageSize = 1000;

    private List<AssetTileViewModel> _all = [];
    private List<AssetTileViewModel> _shown = [];
    private int _columns = 5;
    private long? _loadedRun;
    private CancellationTokenSource? _watching;

    public ObservableCollection<RunRow> Runs { get; } = [];

    [ObservableProperty]
    public partial RunRow? SelectedRun { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<TileRow> Rows { get; set; } = [];

    [ObservableProperty]
    public partial string Summary { get; set; } = "Pick a run.";

    [ObservableProperty]
    public partial bool OnlyWithFindings { get; set; }

    /// <summary>The labels the run gave, each with the number of files that carry it. The first is "every label".</summary>
    public ObservableCollection<LabelChoice> Labels { get; } = [];

    /// <summary>Only the files that carry this label.</summary>
    [ObservableProperty]
    public partial LabelChoice? SelectedLabel { get; set; }

    public bool HasLabels => Labels.Count > 1;

    private bool _listing;

    partial void OnSelectedLabelChanged(LabelChoice? value)
    {
        if (!_listing) Show();
    }

    /// <summary>The label a tool gave a finding in its data, when it gave one.</summary>
    private static string? LabelOf(StoredFindingDto finding) =>
        finding.Data.ValueKind == System.Text.Json.JsonValueKind.Object && finding.Data.TryGetProperty("label", out var label)
        && label.ValueKind == System.Text.Json.JsonValueKind.String ? label.GetString() : null;

    private void ListLabels()
    {
        var counted = _all.SelectMany(tile => tile.Labels).GroupBy(label => label).OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => new LabelChoice(g.Key, g.Count())).ToList();
        if (counted.SequenceEqual(Labels.Skip(1))) return;
        var chosen = SelectedLabel?.Label;
        _listing = true;
        try
        {
            Labels.Clear();
            Labels.Add(new LabelChoice(null, 0));
            foreach (var choice in counted) Labels.Add(choice);
            SelectedLabel = Labels.FirstOrDefault(choice => choice.Label == chosen) ?? Labels[0];
        }
        finally
        {
            _listing = false;
        }
        OnPropertyChanged(nameof(HasLabels));
    }

    [ObservableProperty]
    public partial string? Error { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsViewing), nameof(ViewedTitle))]
    public partial AssetTileViewModel? Viewed { get; set; }

    [ObservableProperty]
    public partial Task<Bitmap?>? ViewedPicture { get; set; }

    public bool IsViewing => Viewed is not null;

    public string ViewedTitle => Viewed is { } tile
        ? $"{_shown.IndexOf(tile) + 1} of {_shown.Count}   {tile.Asset.FileName}   {tile.Boxes.Count} found" + (tile.Whole is null ? "" : "   " + tile.Whole)
        : "";

    partial void OnViewedChanged(AssetTileViewModel? value) =>
        ViewedPicture = value is null ? null : pictures.GetAsync(value.Asset, ImageSize.View, problem => Error = problem);

    partial void OnSelectedRunChanged(RunRow? value)
    {
        if (value?.Run.Id != _loadedRun) _ = RefreshAsync();
    }

    partial void OnOnlyWithFindingsChanged(bool value) => Show();

    public void Enter()
    {
        _watching?.Cancel();
        var watching = _watching = new CancellationTokenSource();
        _ = WatchAsync(watching.Token);
    }

    public void Leave() => _watching?.Cancel();

    /// <summary>Findings arrive while a run is going: ask again every two seconds while this place is open.</summary>
    private async Task WatchAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            await RefreshAsync();
            try { await Task.Delay(2000, ct); } catch (OperationCanceledException) { return; }
        }
    }

    public async Task RefreshAsync()
    {
        try
        {
            var runs = await client.RunsAsync();
            var selected = SelectedRun?.Run.Id;
            if (runs.Count != Runs.Count || !runs.Select(r => r.Id).SequenceEqual(Runs.Select(r => r.Run.Id)))
            {
                Runs.Clear();
                foreach (var run in runs) Runs.Add(new RunRow(run));
                SelectedRun = Runs.FirstOrDefault(row => row.Run.Id == selected) ?? Runs.FirstOrDefault();
            }
            if (SelectedRun is not { } row)
            {
                _all = [];
                _loadedRun = null;
                Show();
                Summary = Runs.Count == 0 ? "There is no run yet. Start one in the Runs place." : "Pick a run.";
                return;
            }

            var current = await client.RunAsync(row.Run.Id);
            if (_loadedRun != current.Id)
            {
                var tiles = new List<AssetTileViewModel>();
                while (true)
                {
                    var page = await client.SampleAssetsAsync(current.SampleId, tiles.Count, PageSize);
                    tiles.AddRange(page.Items.Select(asset => new AssetTileViewModel(asset, pictures, tile => Viewed = tile)));
                    if (page.Items.Count == 0 || tiles.Count >= page.Total) break;
                }
                _all = tiles;
                _loadedRun = current.Id;
                Viewed = null;
            }

            var byAsset = (await client.FindingsAsync(current.Id)).ToLookup(finding => finding.AssetId);
            foreach (var tile in _all)
            {
                var boxes = byAsset[tile.Asset.Id].Where(f => f.Region?.Box is { Count: 4 }).Select(f => new BoxMark(
                    f.Region!.Box![0], f.Region.Box[1], f.Region.Box[2], f.Region.Box[3],
                    (LabelOf(f) ?? f.Kind) + (f.Score is { } score ? score.ToString(" 0.00", CultureInfo.InvariantCulture) : ""))).ToList();
                if (boxes.Count != tile.Boxes.Count || !boxes.SequenceEqual(tile.Boxes)) tile.Boxes = boxes;
                tile.Labels = [.. byAsset[tile.Asset.Id].Select(LabelOf).OfType<string>().Distinct()];
                // What a tool says of the photo as a whole (no box): shown in words, and its label in the corner of the tile.
                var whole = byAsset[tile.Asset.Id].Where(f => f.Region?.Box is null).ToList();
                tile.Whole = whole.Count == 0 ? null : string.Join("   ", whole.Select(f =>
                    (LabelOf(f) ?? f.Kind) + (f.Score is { } score and > 0 ? score.ToString(" 0.00", CultureInfo.InvariantCulture) : "")));
                var corner = whole.Select(LabelOf).OfType<string>().FirstOrDefault();
                tile.BadgeText = corner is null ? null : corner.StartsWith("level: ", StringComparison.Ordinal) ? corner["level: ".Length..] : corner;
            }
            ListLabels();
            Show();
            var withFindings = _all.Count(tile => tile.Boxes.Count > 0);
            Summary = string.Create(CultureInfo.InvariantCulture,
                $"{current.Tool} on {current.SampleName}: {current.State}, {current.Done + current.Failed} of {current.Total} done.   {current.Findings} found in {withFindings} of {_all.Count} files.");
            OnPropertyChanged(nameof(ViewedTitle));
            Error = null;
        }
        catch (MosaicApiException e)
        {
            Error = e.Message;
        }
    }

    public void SetGridWidth(double width)
    {
        var columns = Math.Max(1, (int)(width / SamplesViewModel.TileSize));
        if (columns == _columns) return;
        _columns = columns;
        Show(force: true);
    }

    /// <summary>Rebuilds the rows only when the set of shown tiles changed, so the grid keeps its place while boxes arrive.</summary>
    private void Show(bool force = false)
    {
        var label = SelectedLabel?.Label;
        var shown = OnlyWithFindings || label is not null
            ? _all.Where(tile => (!OnlyWithFindings || tile.Boxes.Count > 0) && (label is null || tile.Labels.Contains(label))).ToList() : _all;
        if (!force && shown.SequenceEqual(_shown)) return;
        _shown = shown;
        Rows = [.. shown.Chunk(_columns).Select(chunk => new TileRow(chunk))];
    }

    [RelayCommand]
    private void CloseViewer() => Viewed = null;

    [RelayCommand]
    private void Step(string direction)
    {
        if (Viewed is null) return;
        var index = _shown.IndexOf(Viewed) + (direction == "next" ? 1 : -1);
        if (index >= 0 && index < _shown.Count) Viewed = _shown[index];
    }

    [RelayCommand]
    private void DismissError() => Error = null;
}
