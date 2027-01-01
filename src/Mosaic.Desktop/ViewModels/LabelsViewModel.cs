using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Mosaic.Contracts;
using Mosaic.Core;
using Mosaic.Desktop.Controls;
using Mosaic.Desktop.Services;
using Levels = Mosaic.Core.Levels;

namespace Mosaic.Desktop.ViewModels;

/// <summary>One photo in the Labels grid: the level a person gave it, or the tools' guess while nobody has.</summary>
public sealed partial class LabelTileViewModel(LabelItemDto item, PictureCache pictures, Action<LabelTileViewModel> select) : ObservableObject
{
    private Task<Bitmap?>? _thumb;

    public AssetDto Asset { get; } = item.Asset;

    /// <summary>What each run said of the photo as a whole.</summary>
    public IReadOnlyList<SaidDto> Says { get; } = item.Says;

    public Task<Bitmap?> Thumb => _thumb ??= pictures.GetAsync(Asset, ImageSize.Thumb, problem => Problem = problem);

    [ObservableProperty]
    public partial string? Problem { get; set; }

    /// <summary>The level a person gave. Null: not judged yet.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsJudged), nameof(IsGuess), nameof(Badge))]
    public partial FactDto? Level { get; set; } = item.Level;

    [ObservableProperty]
    public partial bool IsCurrent { get; set; }

    /// <summary>The place of the photo in its sample.</summary>
    public int Position { get; init; }

    /// <summary>What the list is sorted by: larger comes first.</summary>
    public double Order { get; set; }

    /// <summary>The tools' guess in a few words ("nude 0.91"). Null when no tool said anything.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Badge), nameof(IsGuess))]
    public partial string? Guess { get; set; }

    public bool IsJudged => Level is not null;
    public bool IsGuess => Level is null && Guess is not null;
    public string? Badge => Level?.Value ?? Guess;

    [RelayCommand]
    private void Select() => select(this);
}

public sealed record LabelRow(IReadOnlyList<LabelTileViewModel> Tiles);

/// <summary>A tool to sort by. No run: every tool, the highest score counts.</summary>
public sealed record LabelToolChoice(LabelRunDto? Run)
{
    public string Title => Run is null ? "(every tool: the highest)" : Run.Done < Run.Total ? $"{Run.Tool}  ({Run.Done} of {Run.Total} done)" : Run.Tool;
}

/// <summary>What one tool said of the photo in view.</summary>
/// <param name="Agrees">True: as the person said. False: not. Null: the person has not said, or the tool gives no level of ours.</param>
public sealed record SaidLine(string Tool, string Level, string Score, bool? Agrees)
{
    public bool IsRight => Agrees == true;
    public bool IsWrong => Agrees == false;
}

/// <summary>One tool's whole-photo levels against the person's, as a line of the table.</summary>
public sealed record LevelScoreRow(string Tool, string Judged, string Mild, string Nude, string Explicit, string Exact);

/// <summary>How many levels there are for one of the model's questions, and whether that is enough to learn it.</summary>
/// <param name="Bar">0 … 100: the smaller side of the question, against the hundred that make a good set.</param>
public sealed record HaveRow(string Text, double Bar, bool Enough);

/// <summary>One tool's labelled boxes against the person's, as a line; the labels one by one as a tooltip.</summary>
public sealed record BoxScoreRow(string Text, string? ByLabel);

/// <summary>
/// The Labels place: the photos of a sample get a level from a person (none, mild, nude, explicit), with what
/// every whole-photo tool said beside it, sorted so that the likely ones come first; and the labelled boxes the
/// body detectors found are said right or wrong, and missed ones drawn. Both give each tool a score, and the
/// answers are what a model of our own can be trained on later.
/// </summary>
public sealed partial class LabelsViewModel(MosaicClient client, PictureCache pictures) : ViewModelBase, IPlace
{
    public override IReadOnlyList<Tip> Tips { get; } =
    [
        new("0 1 2 3", "the level of this photo: none, mild, nude, explicit; then the next photo without a level"),
        new("Space / →", "later: the next photo"),
        new("←", "the photo before"),
        new("U", "undo the last answer: that photo or box has no answer again (also when the answer corrected an earlier one)"),
        new("Tab / click a box", "the next box of this photo (Shift+Tab: the one before)"),
        new("Y / N / I", "the lit box: right / wrong / ignore"),
        new("R", "the lit box is on the right place but shows something else: what is chosen under \"A box shows\""),
        new("Drag on the photo", "draw a box the tools missed; it shows what is chosen under \"A box shows\""),
        new("B", "the boxes off / on"),
        new("F5", "load again (new runs, new numbers)"),
        new("Sort by", "one tool's score, to see what that tool would put first"),
        new("T", "train our own model on the levels given (of every sample); it then says its level of each photo here, as one more tool"),
        new("Most useful first", "the order for training: what the model is least sure of or thinks likely, and not ten shots of one moment"),
        .. PictureLook.Tips,
    ];

    private List<LabelTileViewModel> _all = [];
    private List<LabelTileViewModel> _shown = [];
    private IReadOnlyList<LabelRunDto> _runs = [];
    private int _columns = 4;
    private bool _busy, _listing;
    private int _boxRound;
    private List<BoxItem> _boxes = [];
    private int _box = -1;
    private readonly Stack<(LabelTileViewModel Tile, List<FactDto> Facts)> _undo = new();

    /// <summary>A box of the photo in view: one a tool found (with what a person said of it), or one a person drew.</summary>
    private sealed record BoxItem(LabelBoxDto? Found, FactDto? Fact, RegionDto Region, string Label);

    public ObservableCollection<SampleDto> Samples { get; } = [];

    [ObservableProperty]
    public partial SampleDto? SelectedSample { get; set; }

    public IReadOnlyList<string> ShowOptions { get; } = ["To do", "Judged", "All"];

    [ObservableProperty]
    public partial int ShowIndex { get; set; }

    public IReadOnlyList<string> OrderOptions { get; } = ["Likeliest first", "Tools disagree most", "As in the sample", "Most useful first"];

    private const int UsefulOrder = 3;
    private Dictionary<long, int> _useful = [];

    /// <summary>How many levels there are against what the model needs, one line per question.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<HaveRow> Have { get; set; } = [];

    /// <summary>What our own model said of itself when it was trained last. Null: not trained on this sample yet.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasModelNote))]
    public partial string? ModelNote { get; set; }

    public bool HasModelNote => ModelNote is not null;

    [ObservableProperty]
    public partial bool IsTraining { get; set; }

    [ObservableProperty]
    public partial int OrderIndex { get; set; }

    public ObservableCollection<LabelToolChoice> Tools { get; } = [];

    [ObservableProperty]
    public partial LabelToolChoice? SelectedTool { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<LabelRow> Rows { get; set; } = [];

    [ObservableProperty]
    public partial string Summary { get; set; } = "Pick a sample.";

    [ObservableProperty]
    public partial string? Note { get; set; }

    [ObservableProperty]
    public partial string? Error { get; set; }

    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCurrent))]
    public partial LabelTileViewModel? Current { get; set; }

    public bool HasCurrent => Current is not null;

    [ObservableProperty]
    public partial Task<Bitmap?>? CurrentPicture { get; set; }

    [ObservableProperty]
    public partial string CurrentTitle { get; set; } = "";

    /// <summary>The line of the grid the current photo is in, so the view can keep it in sight.</summary>
    [ObservableProperty]
    public partial int CurrentRow { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<SaidLine> Said { get; set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<BoxMark> CurrentBoxes { get; set; } = [];

    /// <summary>What is said of the lit box, in words. Null: no box is lit.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasBox))]
    public partial string? BoxText { get; set; }

    public bool HasBox => BoxText is not null;

    [ObservableProperty]
    public partial bool ShowBoxes { get; set; } = true;

    public IReadOnlyList<string> BoxLabels => BodyLabels.All;

    /// <summary>What a box drawn by hand shows, and what R says a tool's box shows instead.</summary>
    [ObservableProperty]
    public partial string DrawLabel { get; set; } = BodyLabels.All[0];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLevelScores))]
    public partial IReadOnlyList<LevelScoreRow> LevelScores { get; set; } = [];

    public bool HasLevelScores => LevelScores.Count > 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasBoxScores))]
    public partial IReadOnlyList<BoxScoreRow> BoxScores { get; set; } = [];

    public bool HasBoxScores => BoxScores.Count > 0;

    partial void OnSelectedSampleChanged(SampleDto? value)
    {
        if (!_listing) _ = RefreshAsync();
    }

    partial void OnShowIndexChanged(int value) => Show();

    partial void OnOrderIndexChanged(int value)
    {
        if (value == UsefulOrder) _ = UsefulAsync();
        else
        {
            Sort();
            Show();
        }
    }

    /// <summary>Asks the server which photos are worth an answer most, and lists them in that order.</summary>
    private async Task UsefulAsync()
    {
        if (SelectedSample is not { } sample) return;
        try
        {
            var order = await client.UsefulFirstAsync(sample.Id);
            if (SelectedSample?.Id != sample.Id || OrderIndex != UsefulOrder) return;
            _useful = order.Select((asset, i) => (asset, i)).ToDictionary(pair => pair.asset, pair => pair.i);
        }
        catch (MosaicApiException e)
        {
            Error = e.Message;
        }
        Sort();
        Show();
    }

    /// <summary>Trains our own model on every level given so far and loads the sample again, with the model as one more tool.</summary>
    [RelayCommand]
    private async Task TrainAsync()
    {
        if (SelectedSample is not { } sample || IsTraining) return;
        IsTraining = true;
        try
        {
            Error = null;
            await client.TrainLevelsAsync(sample.Id);
            await RefreshAsync();
        }
        catch (MosaicApiException e)
        {
            Error = e.Message;
        }
        finally
        {
            IsTraining = false;
        }
    }

    partial void OnSelectedToolChanged(LabelToolChoice? value)
    {
        if (_listing) return;
        Sort();
        Show();
    }

    partial void OnShowBoxesChanged(bool value) => Mark();

    partial void OnCurrentChanged(LabelTileViewModel? oldValue, LabelTileViewModel? newValue)
    {
        if (oldValue is not null) oldValue.IsCurrent = false;
        (_boxes, _box) = ([], -1);
        Mark();
        if (newValue is null)
        {
            (CurrentPicture, CurrentTitle, Said) = (null, "", []);
            return;
        }
        newValue.IsCurrent = true;
        var index = _shown.IndexOf(newValue);
        CurrentRow = Math.Max(0, index) / _columns;
        CurrentTitle = $"{index + 1} of {_shown.Count}   {(string.IsNullOrEmpty(newValue.Asset.Folder) ? "" : newValue.Asset.Folder + "/")}{newValue.Asset.FileName}";
        CurrentPicture = pictures.GetAsync(newValue.Asset, ImageSize.View, problem => Error = problem);
        Say();
        _ = LoadBoxesAsync(newValue);
    }

    public void Enter() => _ = RefreshAsync();

    public void Leave()
    {
    }

    private static string Number(double? value) => value is { } number ? number.ToString("0.00", CultureInfo.InvariantCulture) : "–";

    [RelayCommand]
    public async Task RefreshAsync()
    {
        if (IsLoading) return;
        IsLoading = true;
        try
        {
            Error = null;
            var samples = await client.SamplesAsync();
            if (!samples.Select(s => s.Id).SequenceEqual(Samples.Select(s => s.Id)))
            {
                var chosen = SelectedSample?.Id;
                _listing = true;
                Samples.Clear();
                foreach (var sample in samples) Samples.Add(sample);
                SelectedSample = Samples.FirstOrDefault(s => s.Id == chosen) ?? Samples.FirstOrDefault();
                _listing = false;
            }
            if (SelectedSample is not { } picked)
            {
                (_all, _runs) = ([], []);
                Show();
                Summary = "There is no sample yet. Make one in the Samples place.";
                return;
            }

            var sheet = await client.LabelSheetAsync(picked.Id);
            if (SelectedSample?.Id != picked.Id) return;   // another one was picked meanwhile; its own load follows
            var keep = Current?.Asset.Id;
            _runs = sheet.Runs;
            var tool = SelectedTool?.Run?.Tool;
            _listing = true;
            Tools.Clear();
            Tools.Add(new LabelToolChoice(null));
            foreach (var run in _runs) Tools.Add(new LabelToolChoice(run));
            SelectedTool = Tools.FirstOrDefault(choice => choice.Run?.Tool == tool) ?? Tools[0];
            _listing = false;
            _all = [.. sheet.Items.Select((item, i) => new LabelTileViewModel(item, pictures, tile => Current = tile) { Position = i })];
            _undo.Clear();
            var own = _runs.Where(run => run.Tool.StartsWith(BuiltInTool.OwnLevels, StringComparison.Ordinal) && run.Note is not null).Select(run => run.Note!).ToList();
            ModelNote = own.Count == 0 ? null : string.Join("\n", own);
            if (OrderIndex == UsefulOrder)
            {
                var order = await client.UsefulFirstAsync(picked.Id);
                _useful = order.Select((asset, i) => (asset, i)).ToDictionary(pair => pair.asset, pair => pair.i);
            }
            Sort();
            Show(_all.FirstOrDefault(tile => tile.Asset.Id == keep));
            Score();
            Note = _runs.Count == 0
                ? "No tool has said anything of these photos as a whole yet. Start one in Runs on this sample (nsfw-freepik, nsfw-marqo, nudenet …); levels can be given all the same."
                : null;
            _ = BoxScoresAsync();
        }
        catch (MosaicApiException e)
        {
            Error = e.Message;
        }
        finally
        {
            (IsLoading, _listing) = (false, false);
        }
    }

    /// <summary>Gives every photo its place in the order chosen, and its guess in words.</summary>
    private void Sort()
    {
        var only = SelectedTool?.Run?.RunId;
        foreach (var tile in _all)
        {
            var says = only is null ? tile.Says : [.. tile.Says.Where(said => said.RunId == only)];
            var top = says.OrderByDescending(said => said.Score).FirstOrDefault();
            tile.Guess = top is null ? null : $"{top.Level} {Number(top.Score)}";
            tile.Order = OrderIndex switch
            {
                0 => top?.Score ?? -1,
                1 => tile.Says.Count < 2 ? -1 : tile.Says.Max(said => said.Score) - tile.Says.Min(said => said.Score),
                UsefulOrder => _useful.TryGetValue(tile.Asset.Id, out var place) ? -place : double.NegativeInfinity,
                _ => -tile.Position,
            };
        }
        _all = [.. _all.OrderByDescending(tile => tile.Order).ThenBy(tile => tile.Position)];
    }

    /// <summary>Lists the photos "Show" asks for. A photo stays in the list after its answer, until the list is made anew.</summary>
    private void Show(LabelTileViewModel? keep = null)
    {
        keep ??= Current;
        _shown = ShowIndex switch
        {
            0 => [.. _all.Where(tile => !tile.IsJudged || ReferenceEquals(tile, keep))],
            1 => [.. _all.Where(tile => tile.IsJudged)],
            _ => _all,
        };
        Rows = [.. _shown.Chunk(_columns).Select(chunk => new LabelRow(chunk))];
        var next = keep is not null && _shown.Contains(keep) ? keep : _shown.FirstOrDefault();
        if (ReferenceEquals(next, Current) && next is not null)
        {
            // The same photo at a new place in the list.
            var index = _shown.IndexOf(next);
            CurrentRow = index / _columns;
            CurrentTitle = $"{index + 1} of {_shown.Count}   {(string.IsNullOrEmpty(next.Asset.Folder) ? "" : next.Asset.Folder + "/")}{next.Asset.FileName}";
        }
        else Current = next;
        Count();
    }

    private void Count()
    {
        if (SelectedSample is not { } sample) return;
        var by = _all.Where(tile => tile.IsJudged).GroupBy(tile => tile.Level!.Value!).ToDictionary(g => g.Key, g => g.Count());
        var judged = by.Values.Sum();
        Summary = $"{sample.Name}: {_all.Count} photos, {judged} with a level"
            + (judged == 0 ? "" : " (" + string.Join(", ", Levels.All.Select(level => $"{by.GetValueOrDefault(level)} {level}")) + ")")
            + $".   {_shown.Count} in this list.";
        // What the model needs: for each of its questions, photos on both sides of it.
        var ranks = _all.Where(tile => tile.IsJudged).Select(tile => Levels.Rank(tile.Level!.Value) ?? 0).ToList();
        Have = judged == 0 ? [] : [.. Enumerable.Range(1, Levels.All.Count - 1).Select(cut =>
        {
            var (are, not) = (ranks.Count(rank => rank >= cut), ranks.Count(rank => rank < cut));
            var few = Math.Min(are, not);
            var side = are <= not ? "that are" : "that are not";
            var verdict = few < LevelModel.MinEach ? $"{LevelModel.MinEach - few} more {side}, and the model can learn this"
                : few < GoodSet ? $"enough to learn from; about {GoodSet} on each side make a good set ({GoodSet - few} more {side})"
                : "a good set";
            return new HaveRow($"{Levels.All[cut]} or more: {are} are, {not} are not.   {verdict}.", Math.Min(100, 100.0 * few / GoodSet), few >= LevelModel.MinEach);
        })];
    }

    /// <summary>About this many photos on each side of a question are a good set for a model this small. A rule of thumb:
    /// what the model says of itself after training (its note) is the better guide.</summary>
    private const int GoodSet = 100;

    public void SetGridWidth(double width)
    {
        var columns = Math.Max(1, (int)(width / SamplesViewModel.TileSize));
        if (columns == _columns) return;
        _columns = columns;
        Show();
    }

    /// <summary>What each tool said of the photo in view, and whether that is what the person said.</summary>
    private void Say()
    {
        if (Current is not { } tile)
        {
            Said = [];
            return;
        }
        var truth = Levels.Rank(tile.Level?.Value);
        Said = [.. _runs.Select(run =>
        {
            var said = tile.Says.FirstOrDefault(one => one.RunId == run.RunId);
            if (said is null) return new SaidLine(run.Tool, "(nothing yet)", "", null);
            // A tool that only knows "plain or not" agrees when the person said none to its none, and more than none to its nsfw.
            bool? agrees = truth is not { } rank ? null
                : Levels.Rank(said.Level) is { } own ? own == rank : said.Level == Levels.Nsfw ? rank > 0 : null;
            return new SaidLine(run.Tool, said.Level, Number(said.Score), agrees);
        })];
    }

    /// <summary>The tools' levels against the person's, over every photo of the sample that has a level.</summary>
    private void Score()
    {
        static string Cell(LevelScore score, bool withOrder) => score.Right + score.Wrong + score.Missed == 0 ? "–"
            : $"P {Number(score.Precision)}  R {Number(score.Recall)}" + (withOrder ? $"  AP {Number(score.AveragePrecision)}" : "");
        LevelScores = [.. _runs.Select(run =>
        {
            List<LevelCase> judged = [.. _all.Where(tile => tile.IsJudged)
                .Select(tile => (Tile: tile, Said: tile.Says.FirstOrDefault(said => said.RunId == run.RunId))).Where(pair => pair.Said is not null)
                .Select(pair => new LevelCase(pair.Tile.Level!.Value!, pair.Said!.Level, pair.Said.Score))];
            var scores = LevelScoring.Score(judged);
            return new LevelScoreRow(run.Tool, judged.Count.ToString(CultureInfo.InvariantCulture),
                Cell(scores[0], true), Cell(scores[1], true), Cell(scores[2], true), Number(LevelScoring.Exact(judged)));
        }).Where(_ => _all.Any(tile => tile.IsJudged))];
    }

    private async Task BoxScoresAsync()
    {
        if (SelectedSample is not { } sample) return;
        try
        {
            var scores = await client.LabelBoxScoresAsync(sample.Id);
            if (SelectedSample?.Id != sample.Id) return;
            BoxScores = [.. scores.Where(score => score.Right + score.Wrong + score.Missed > 0).Select(score => new BoxScoreRow(
                $"{score.Tool}: {score.Right} right, {score.Wrong} wrong, {score.Missed} missed.   P {Number(score.Precision)}  R {Number(score.Recall)}   ({score.NotJudged} boxes not judged)",
                string.Join("\n", score.ByLabel.Select(label => $"{label.Label}: {label.Right} right, {label.Wrong} wrong, {label.Missed} missed"))))];
        }
        catch (MosaicApiException)
        {
            // Only numbers: the next load asks again.
        }
    }

    // ---- The level of the photo ----

    [RelayCommand]
    private async Task LevelAsync(string level)
    {
        if (Current is not { } tile || Levels.Rank(level) is null) return;
        await GuardAsync(async () =>
        {
            if (tile.Level?.Value != level)
            {
                var fact = await client.AddFactAsync(new CreateFactRequest(tile.Asset.Id, FactKind.Level, FactAnswer.Yes, Replaces: tile.Level?.Id, Value: level));
                tile.Level = fact;
                _undo.Push((tile, [fact]));
                Score();
                Count();
            }
            // On to the next photo that has no level; with none left, stay and say so.
            var from = _shown.IndexOf(tile);
            var next = _shown.Skip(from + 1).FirstOrDefault(other => !other.IsJudged);
            if (next is not null) Current = next;
            else
            {
                Say();
                Note = "Every photo after this one in the list has its level. F5 makes the list anew.";
            }
        });
    }

    [RelayCommand]
    private void Step(string direction)
    {
        if (Current is null) return;
        var index = _shown.IndexOf(Current) + (direction == "next" ? 1 : -1);
        if (index >= 0 && index < _shown.Count) Current = _shown[index];
    }

    /// <summary>Takes the last answer back: a level (the photo is to do again) or what was said of a box.</summary>
    [RelayCommand]
    private async Task UndoAsync()
    {
        if (_undo.Count == 0) return;
        await GuardAsync(async () =>
        {
            var (tile, facts) = _undo.Pop();
            foreach (var fact in facts.AsEnumerable().Reverse()) await client.WithdrawFactAsync(fact.Id);
            if (facts.Any(fact => fact.Kind == FactKind.Level))
            {
                tile.Level = null;
                Score();
                Count();
            }
            if (!_shown.Contains(tile)) Show(tile);
            if (ReferenceEquals(Current, tile))
            {
                Say();
                await LoadBoxesAsync(tile);
            }
            else Current = tile;
            if (facts.Any(fact => fact.Kind == FactKind.Body)) _ = BoxScoresAsync();
        });
    }

    // ---- The boxes of the photo ----

    private async Task LoadBoxesAsync(LabelTileViewModel tile, int? light = null)
    {
        var round = ++_boxRound;
        if (SelectedSample is not { } sample) return;
        try
        {
            var sheet = await client.LabelBoxesAsync(sample.Id, tile.Asset.Id);
            if (round != _boxRound || !ReferenceEquals(Current, tile)) return;
            var left = sheet.Facts.ToList();
            var boxes = new List<BoxItem>();
            foreach (var found in sheet.Boxes)
            {
                var here = Box.FromArray(found.Region.Box)!.Value;
                // What a person said of this label on this place; of several, the one that covers it best.
                var fact = left.Where(f => f.Value == found.Label)
                    .Select(f => (Fact: f, Overlap: Box.FromArray(f.Region!.Box)!.Value.Overlap(here)))
                    .Where(pair => pair.Overlap >= BoxMatching.DefaultOverlap).OrderByDescending(pair => pair.Overlap).Select(pair => pair.Fact).FirstOrDefault();
                if (fact is not null) left.Remove(fact);
                boxes.Add(new BoxItem(found, fact, found.Region, found.Label));
            }
            // What a person confirmed where no tool found it: drawn by hand, or the label put right.
            boxes.AddRange(left.Where(f => f.Answer == FactAnswer.Yes).Select(f => new BoxItem(null, f, f.Region!, f.Value!)));
            _boxes = boxes;
            _box = light is { } index && index < boxes.Count ? index : -1;
            Mark();
        }
        catch (MosaicApiException e)
        {
            Error = e.Message;
        }
    }

    /// <summary>Draws the boxes on the photo and says what the lit one is.</summary>
    private void Mark()
    {
        var names = _runs.ToDictionary(run => run.RunId, run => run.Tool);
        var several = _boxes.Select(box => box.Found?.RunId).OfType<long>().Distinct().Count() > 1;
        string Words(BoxItem box) => (several && box.Found is { } found ? names.GetValueOrDefault(found.RunId, "?") + ": " : "") + box.Label
            + (box.Found?.Score is { } score ? " " + Number(score) : "");
        CurrentBoxes = !ShowBoxes ? [] : [.. _boxes.Select((box, i) => new BoxMark(box.Region.Box![0], box.Region.Box[1], box.Region.Box[2], box.Region.Box[3],
            Words(box), Verified: box.Fact is not null, Rejected: box.Fact?.Answer == FactAnswer.No, Current: i == _box, Ignored: box.Fact?.Answer == FactAnswer.Ignore))];
        BoxText = _box < 0 || _box >= _boxes.Count ? null : _boxes[_box] switch
        {
            { Found: null } drawn => $"Box {_box + 1} of {_boxes.Count}: {drawn.Label}, marked by hand.  N takes it back.",
            { Fact: null } guess => $"Box {_box + 1} of {_boxes.Count}: {Words(guess)}.  Right (Y), wrong (N), ignore (I), or something else (R)?",
            var said => $"Box {_box + 1} of {_boxes.Count}: {Words(said)}.  Said: {said.Fact!.Answer switch { FactAnswer.Yes => "right", FactAnswer.No => "wrong", _ => "ignore" }}.",
        };
    }

    [RelayCommand]
    private void NextBox(string direction)
    {
        if (_boxes.Count == 0 || !ShowBoxes) return;
        _box = direction == "next" ? (_box + 1) % _boxes.Count : (_box <= 0 ? _boxes.Count : _box) - 1;
        Mark();
    }

    [RelayCommand]
    private void Picked(BoxMark box)
    {
        var index = CurrentBoxes.ToList().IndexOf(box);
        if (index < 0) return;
        _box = index;
        Mark();
    }

    /// <summary>Says of the lit box: right (yes), wrong (no) or ignore. Then the next box nobody has said anything of is lit.</summary>
    [RelayCommand]
    private async Task BoxAsync(string answer)
    {
        if (Current is not { } tile || _box < 0 || _box >= _boxes.Count) return;
        var box = _boxes[_box];
        await GuardAsync(async () =>
        {
            if (box.Found is null)
            {
                // A box a person marked: it can only be taken back.
                if (answer != FactAnswer.No) return;
                await client.WithdrawFactAsync(box.Fact!.Id);
            }
            else
            {
                if (box.Fact?.Answer == answer) return;
                var fact = await client.AddFactAsync(new CreateFactRequest(tile.Asset.Id, FactKind.Body, answer, FromFinding: box.Found.FindingId,
                    Replaces: box.Fact?.Id, Value: box.Label));
                _undo.Push((tile, [fact]));
            }
            await AfterBoxAsync(tile);
        });
    }

    /// <summary>The lit box is on the right place but shows something else: the tool's label is wrong there, the chosen one is right.</summary>
    [RelayCommand]
    private async Task RelabelAsync()
    {
        if (Current is not { } tile || _box < 0 || _box >= _boxes.Count || _boxes[_box] is not { Found: { } found } box || box.Label == DrawLabel) return;
        await GuardAsync(async () =>
        {
            var no = await client.AddFactAsync(new CreateFactRequest(tile.Asset.Id, FactKind.Body, FactAnswer.No, FromFinding: found.FindingId,
                Replaces: box.Fact?.Id, Value: box.Label));
            var yes = await client.AddFactAsync(new CreateFactRequest(tile.Asset.Id, FactKind.Body, FactAnswer.Yes, found.Region, Value: DrawLabel));
            _undo.Push((tile, [no, yes]));
            await AfterBoxAsync(tile);
        });
    }

    [RelayCommand]
    private async Task DrawnAsync(BoxMark drawn)
    {
        if (Current is not { } tile) return;
        await GuardAsync(async () =>
        {
            var region = new RegionDto([Math.Round(drawn.X, 5), Math.Round(drawn.Y, 5), Math.Round(drawn.Width, 5), Math.Round(drawn.Height, 5)]);
            var fact = await client.AddFactAsync(new CreateFactRequest(tile.Asset.Id, FactKind.Body, FactAnswer.Yes, region, Value: DrawLabel));
            _undo.Push((tile, [fact]));
            ShowBoxes = true;
            await AfterBoxAsync(tile, stay: true);
        });
    }

    private async Task AfterBoxAsync(LabelTileViewModel tile, bool stay = false)
    {
        var was = _box;
        await LoadBoxesAsync(tile);
        if (!ReferenceEquals(Current, tile)) return;
        // On to the next box of a tool that has no answer, going round once; with none left no box is lit.
        if (!stay && _boxes.Count > 0)
        {
            var order = Enumerable.Range(1, _boxes.Count).Select(step => (Math.Max(was, 0) + step) % _boxes.Count);
            _box = order.Where(i => _boxes[i] is { Found: not null, Fact: null }).DefaultIfEmpty(-1).First();
        }
        Mark();
        _ = BoxScoresAsync();
    }

    private async Task GuardAsync(Func<Task> action)
    {
        if (_busy) return;   // a key held down must not answer twice for one photo
        _busy = true;
        try
        {
            (Error, Note) = (null, null);
            await action();
        }
        catch (MosaicApiException e)
        {
            Error = e.Message;
        }
        finally
        {
            _busy = false;
        }
    }

    [RelayCommand]
    private void DismissError() => Error = null;
}
