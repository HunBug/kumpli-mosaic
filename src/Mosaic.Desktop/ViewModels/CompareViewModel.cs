using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Mosaic.Contracts;
using Mosaic.Core;
using Mosaic.Desktop.Controls;
using Mosaic.Desktop.Services;

namespace Mosaic.Desktop.ViewModels;

/// <summary>
/// The Compare place: two runs on the same pictures, and where they disagree. It says where to look; which
/// run is right is said in the Verify place, which this place opens on exactly these differences.
/// </summary>
public sealed partial class CompareViewModel(MosaicClient client, PictureCache pictures, BoxFilter? sizes = null) : ViewModelBase, IPlace
{
    public override IReadOnlyList<Tip> Tips { get; } =
    [
        new("J", "judge the differences in Verify (from a large picture: starting at that photo)"),
        new("Click a picture", "open it large"),
        new("→ / Space", "next picture"),
        new("← / Backspace", "previous picture"),
        new("Esc", "close the large picture"),
        new("Slider: smallest face", "hides smaller boxes here and in Verify; they stay unjudged"),
        new("⇄", "swap first and second"),
        .. PictureLook.Tips,
    ];

    private RunComparisonDto? _result;
    private List<AssetTileViewModel> _all = [];
    private List<AssetTileViewModel> _shown = [];
    private Dictionary<long, ComparedAssetDto> _byAsset = [];
    private int _columns = 5;
    private (long First, long Second)? _loaded;
    private bool _settled;
    private bool _picking;
    private CancellationTokenSource? _watching;

    public ObservableCollection<RunRow> Runs { get; } = [];

    [ObservableProperty]
    public partial RunRow? First { get; set; }

    [ObservableProperty]
    public partial RunRow? Second { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<TileRow> Rows { get; set; } = [];

    [ObservableProperty]
    public partial string Summary { get; set; } = "Pick two runs.";

    /// <summary>One line per run: what it found and how fast.</summary>
    [ObservableProperty]
    public partial string? FirstLine { get; set; }

    [ObservableProperty]
    public partial string? SecondLine { get; set; }

    /// <summary>Boxes smaller than this are not shown and not counted here (crowds). The same slider as in Verify.</summary>
    public BoxFilter Sizes { get; } = sizes ?? new BoxFilter();

    /// <summary>How much the slider hides.</summary>
    [ObservableProperty]
    public partial string? SizeNote { get; set; }

    public IReadOnlyList<string> ShowOptions { get; } = ["Open differences", "All differences", "All files"];

    /// <summary>0: files with a difference nobody has judged yet. 1: every file where the two differ. 2: every file.</summary>
    [ObservableProperty]
    public partial int ShowIndex { get; set; }

    /// <summary>Set by the window: opens the Verify place on the differences of these two runs, at this photo.</summary>
    public Action<long, long, long?>? JudgeRequested { get; set; }

    [RelayCommand]
    private void Judge()
    {
        if (First is { } a && Second is { } b && a.Run.Id != b.Run.Id) JudgeRequested?.Invoke(a.Run.Id, b.Run.Id, Viewed?.Asset.Id);
    }

    [ObservableProperty]
    public partial string? Error { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsViewing), nameof(ViewedTitle))]
    public partial AssetTileViewModel? Viewed { get; set; }

    [ObservableProperty]
    public partial Task<Bitmap?>? ViewedPicture { get; set; }

    public bool IsViewing => Viewed is not null;

    public string ViewedTitle => Viewed is { } tile && _byAsset.TryGetValue(tile.Asset.Id, out var compared)
        ? $"{_shown.IndexOf(tile) + 1} of {_shown.Count}   {tile.Asset.FileName}   {compared.Both} both, {compared.OnlyFirst} only first, {compared.OnlySecond} only second"
        : "";

    partial void OnViewedChanged(AssetTileViewModel? value) =>
        ViewedPicture = value is null ? null : pictures.GetAsync(value.Asset, ImageSize.View, problem => Error = problem);

    partial void OnFirstChanged(RunRow? value) => PickChanged();

    partial void OnSecondChanged(RunRow? value) => PickChanged();

    private void PickChanged()
    {
        if (!_picking) _ = RefreshAsync();
    }

    partial void OnShowIndexChanged(int value) => Show();

    public void Enter()
    {
        _settled = false;   // facts may have been added in Verify since: the scores are asked for again
        Sizes.PropertyChanged -= OnSizesChanged;
        Sizes.PropertyChanged += OnSizesChanged;
        _watching?.Cancel();
        var watching = _watching = new CancellationTokenSource();
        _ = WatchAsync(watching.Token);
    }

    public void Leave()
    {
        Sizes.PropertyChanged -= OnSizesChanged;
        _watching?.Cancel();
    }

    private void OnSizesChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        Rebuild();
        OnPropertyChanged(nameof(ViewedTitle));
    }

    /// <summary>The tiles from the last answer of the server, without the boxes the slider hides. A picture
    /// whose only differences are hidden boxes is no longer one where the two differ.</summary>
    private void Rebuild()
    {
        if (_result is not { } result) return;
        var hidden = 0;
        var assets = result.Assets.Select(asset =>
        {
            var boxes = asset.Boxes.Where(box => box.Region.Box is { Count: 4 } region && Sizes.Shows(region)).ToList();
            hidden += asset.Boxes.Count - boxes.Count;
            return asset with
            {
                Boxes = boxes,
                Both = boxes.Count(box => box.Side == ComparedSide.Both),
                OnlyFirst = boxes.Count(box => box.Side == ComparedSide.First),
                OnlySecond = boxes.Count(box => box.Side == ComparedSide.Second),
                Open = boxes.Count(box => box.Side != ComparedSide.Both && box.Answer is null),
            };
        }).ToList();
        _byAsset = assets.ToDictionary(asset => asset.Asset.Id);
        SizeNote = hidden == 0 ? null : string.Create(CultureInfo.InvariantCulture,
            $"{hidden} small boxes hidden.   Shown: {assets.Sum(a => a.OnlyFirst)} only the first, {assets.Sum(a => a.OnlySecond)} only the second, {assets.Sum(a => a.Open)} not judged yet.");

        var known = _all.ToDictionary(tile => tile.Asset.Id);
        var (firstName, secondName) = (Name(result.First), Name(result.Second));
        // The pictures with the most still to decide first.
        _all = [.. assets.OrderByDescending(asset => asset.Open).ThenByDescending(asset => asset.OnlyFirst + asset.OnlySecond).ThenBy(asset => asset.Asset.Id)
            .Select(asset =>
            {
                var tile = known.GetValueOrDefault(asset.Asset.Id) ?? new AssetTileViewModel(asset.Asset, pictures, opened => Viewed = opened) { CountInBadge = false };
                var boxes = asset.Boxes.Select(box => Mark(box, firstName, secondName)).ToList();
                if (!boxes.SequenceEqual(tile.Boxes)) tile.Boxes = boxes;
                tile.BadgeText = asset.OnlyFirst + asset.OnlySecond == 0 ? null
                    : string.Join("  ", new[] { asset.OnlyFirst > 0 ? $"1st +{asset.OnlyFirst}" : null, asset.OnlySecond > 0 ? $"2nd +{asset.OnlySecond}" : null }.Where(part => part is not null))
                      + (asset.Open == 0 ? "  ✓" : "");
                return tile;
            })];
        Show();
    }

    /// <summary>Runs may still be going: ask again every two seconds while this place is open.</summary>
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
            // A grouping is a run too, but there is nothing to compare in it.
            var runs = (await client.RunsAsync()).Where(run => run.Tool != BuiltInTool.GroupFaces).ToList();
            if (!runs.SequenceEqual(Runs.Select(row => row.Run), RunIdAndState.Instance))
            {
                var (first, second) = (First?.Run.Id, Second?.Run.Id);
                _picking = true;
                try
                {
                    Runs.Clear();
                    foreach (var run in runs) Runs.Add(new RunRow(run));
                    First = Runs.FirstOrDefault(row => row.Run.Id == first);
                    Second = Runs.FirstOrDefault(row => row.Run.Id == second);
                    // Nothing picked yet: the newest run, against the newest other run on the same sample.
                    if (First is null && Second is null && Runs.FirstOrDefault() is { } newest
                        && Runs.FirstOrDefault(row => row.Run.Id != newest.Run.Id && row.Run.SampleId == newest.Run.SampleId) is { } other)
                        (First, Second) = (other, newest);
                }
                finally
                {
                    _picking = false;
                }
            }

            if (First is not { } a || Second is not { } b || a.Run.Id == b.Run.Id)
            {
                Clear(Runs.Count < 2 ? "Comparing needs two runs. Start them in the Runs place: tick two tools, one sample."
                    : First is not null && First.Run.Id == Second?.Run.Id ? "Pick two different runs." : "Pick two runs.");
                return;
            }
            // Finished runs do not change: once loaded, there is nothing to ask again.
            if (_loaded == (a.Run.Id, b.Run.Id) && _settled) return;

            var result = await client.CompareAsync(a.Run.Id, b.Run.Id);
            if (_loaded != (a.Run.Id, b.Run.Id))
            {
                _all = [];
                Viewed = null;
            }
            _loaded = (a.Run.Id, b.Run.Id);
            _settled = result.First.Waiting + result.First.Working + result.Second.Waiting + result.Second.Working == 0;
            _result = result;
            Rebuild();

            // Both lines change together, so the two are never shown from different moments.
            var (firstScore, secondScore) = (await client.ScoreAsync(a.Run.Id), await client.ScoreAsync(b.Run.Id));
            FirstLine = Line("First", result.First, result.Both + result.OnlyFirst) + Judged(firstScore);
            SecondLine = Line("Second", result.Second, result.Both + result.OnlySecond) + Judged(secondScore);
            Summary = string.Create(CultureInfo.InvariantCulture,
                $"{result.Compared} files done by both.   Both found {result.Both}") +
                (result.AverageOverlap is { } overlap ? string.Create(CultureInfo.InvariantCulture, $" (boxes overlap {overlap:0.00} on average)") : "") +
                string.Create(CultureInfo.InvariantCulture,
                    $", only the first {result.OnlyFirst}, only the second {result.OnlySecond}.   They differ in {result.Differing} {(result.Differing == 1 ? "file" : "files")}; {result.Assets.Sum(asset => asset.Open)} differences in {result.Assets.Count(asset => asset.Open > 0)} files are not judged yet.") +
                (_settled ? "" : "   Still running.");
            OnPropertyChanged(nameof(ViewedTitle));
            Error = null;
        }
        catch (MosaicApiException e)
        {
            Error = e.Message;
        }
    }

    private static string Name(RunDto run) => $"#{run.Id} {run.Tool}";

    private static string Line(string which, RunDto run, int found) => string.Create(CultureInfo.InvariantCulture,
        $"{which}: #{run.Id} {run.Tool} {run.ToolVersion}   {found} found in the compared files") +
        (run.AverageMs is { } ms ? string.Create(CultureInfo.InvariantCulture, $"   {ms / 1000:0.00} s each") : "") +
        (run.Settings.GetRawText() is var settings and not "{}" ? "   settings " + settings : "");

    /// <summary>The run against what a person said in Verify. Empty while nothing of it is judged.</summary>
    private static string Judged(RunScoreDto score) => score.Right + score.Wrong + score.Missed == 0 ? "   (nothing judged yet)"
        : string.Create(CultureInfo.InvariantCulture, $"   judged: {score.Right} right, {score.Wrong} wrong, {score.Missed} missed") +
          (score.Precision is { } precision ? string.Create(CultureInfo.InvariantCulture, $"   precision {precision:0.00}") : "") +
          (score.Recall is { } recall ? string.Create(CultureInfo.InvariantCulture, $"   recall {recall:0.00}") : "");

    private static BoxMark Mark(ComparedBoxDto box, string firstName, string secondName)
    {
        var region = box.Region.Box!;
        static string Score(double? score) => score is { } value ? value.ToString(" 0.00", CultureInfo.InvariantCulture) : "";
        // What a person has judged is drawn solid, as everywhere: green a face, red not a face, grey ignored.
        var said = box.Answer switch { FactAnswer.Yes => ": a face", FactAnswer.No => ": not a face", FactAnswer.Ignore => ": ignored", _ => "" };
        var (label, side) = box.Side switch
        {
            ComparedSide.First => ($"only {firstName}{Score(box.ScoreFirst)}", BoxSide.OnlyFirst),
            ComparedSide.Second => ($"only {secondName}{Score(box.ScoreSecond)}", BoxSide.OnlySecond),
            _ => ("both, overlap" + Score(box.Overlap), BoxSide.Both),
        };
        return new BoxMark(region[0], region[1], region[2], region[3], label + said, Verified: box.Answer is not null, Side: side,
            Rejected: box.Answer == FactAnswer.No, Ignored: box.Answer == FactAnswer.Ignore);
    }

    private void Clear(string summary)
    {
        _all = [];
        _byAsset = [];
        _result = null;
        SizeNote = null;
        _loaded = null;
        _settled = false;
        Viewed = null;
        Show();
        (Summary, FirstLine, SecondLine) = (summary, null, null);
    }

    public void SetGridWidth(double width)
    {
        var columns = Math.Max(1, (int)(width / SamplesViewModel.TileSize));
        if (columns == _columns) return;
        _columns = columns;
        Show(force: true);
    }

    private void Show(bool force = false)
    {
        var shown = ShowIndex switch
        {
            0 => _all.Where(tile => _byAsset.TryGetValue(tile.Asset.Id, out var asset) && asset.Open > 0).ToList(),
            1 => _all.Where(tile => tile.BadgeText is not null).ToList(),
            _ => _all,
        };
        if (!force && shown.SequenceEqual(_shown)) return;
        _shown = shown;
        Rows = [.. shown.Chunk(_columns).Select(chunk => new TileRow(chunk))];
    }

    [RelayCommand]
    private void Swap()
    {
        _picking = true;
        (First, Second) = (Second, First);
        _picking = false;
        _ = RefreshAsync();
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

    /// <summary>The picker is rebuilt only when a run came, went or changed its state.</summary>
    private sealed class RunIdAndState : IEqualityComparer<RunDto>
    {
        public static readonly RunIdAndState Instance = new();
        public bool Equals(RunDto? x, RunDto? y) => x?.Id == y?.Id && x?.State == y?.State;
        public int GetHashCode(RunDto run) => run.Id.GetHashCode();
    }
}
