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

/// <summary>One face to judge: a small picture of it, and what a person has said so far.</summary>
public sealed partial class FaceTileViewModel(ReviewItemDto item, PictureCache pictures, Action<FaceTileViewModel> select) : ObservableObject
{
    private Task<Bitmap?>? _crop;

    public long? FindingId { get; } = item.FindingId;
    public AssetDto Asset { get; } = item.Asset;
    public RegionDto Region { get; } = item.Region;
    public double? Score { get; } = item.Score;

    public Task<Bitmap?> Crop => _crop ??= pictures.GetCropAsync(Asset, Region.Box!, problem => Problem = problem);

    [ObservableProperty]
    public partial string? Problem { get; set; }

    /// <summary>The fact that says "a face" or "not a face". Null: still only the tool's guess.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsGuess), nameof(IsFace), nameof(IsNotFace), nameof(Caption))]
    public partial FactDto? Judgement { get; set; } = item.Judgement;

    /// <summary>The fact that says who it is.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Caption))]
    public partial FactDto? Person { get; set; } = item.Person;

    [ObservableProperty]
    public partial bool IsCurrent { get; set; }

    public bool IsGuess => Judgement is null;
    public bool IsFace => Judgement?.Answer == FactAnswer.Yes;
    public bool IsNotFace => Judgement?.Answer == FactAnswer.No;

    public string Caption => Person?.Person?.Name
        ?? (IsNotFace ? "not a face" : FindingId is null ? "drawn by hand"
            : Score is { } score ? score.ToString("0.00", CultureInfo.InvariantCulture) : "");

    [RelayCommand]
    private void Select() => select(this);
}

public sealed record FaceRow(IReadOnlyList<FaceTileViewModel> Tiles);

/// <summary>
/// The Verify place: go through what a run found, the least certain first, and say what is true. Every
/// answer is a fact; facts are only ever added, so "undo" and "change my mind" add facts too.
/// </summary>
public sealed partial class VerifyViewModel(MosaicClient client, PictureCache pictures) : ViewModelBase, IPlace
{
    public const double TileSize = 116;

    /// <summary>What one key press did, so it can be taken back: the facts it added.</summary>
    private sealed record Done(FaceTileViewModel Tile, long? JudgementFact, long? PersonFact, bool Added);

    private List<FaceTileViewModel> _all = [];
    private List<FaceTileViewModel> _shown = [];
    private List<PersonDto> _persons = [];
    private readonly List<Done> _done = [];
    private int _columns = 5;
    private long? _loadedRun;
    private bool _busy;

    public ObservableCollection<RunRow> Runs { get; } = [];

    [ObservableProperty]
    public partial RunRow? SelectedRun { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<FaceRow> Rows { get; set; } = [];

    [ObservableProperty]
    public partial bool OnlyUnjudged { get; set; } = true;

    [ObservableProperty]
    public partial string Summary { get; set; } = "Pick a run.";

    [ObservableProperty]
    public partial string? Error { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCurrent), nameof(CurrentTitle))]
    public partial FaceTileViewModel? Current { get; set; }

    public bool HasCurrent => Current is not null;

    /// <summary>The whole photo of the current face, to see it in its surroundings.</summary>
    [ObservableProperty]
    public partial Task<Bitmap?>? CurrentPicture { get; set; }

    /// <summary>Every face of that photo; the current one drawn thicker.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<BoxMark> CurrentBoxes { get; set; } = [];

    public string CurrentTitle => Current is { } tile ? $"{_shown.IndexOf(tile) + 1} of {_shown.Count}   {tile.Asset.FileName}" : "";

    /// <summary>The row of the grid the current face is in, so the view can keep it in sight.</summary>
    public int CurrentRow => Current is { } tile && _shown.IndexOf(tile) is >= 0 and var index ? index / _columns : 0;

    // ---- naming ----

    [ObservableProperty]
    public partial string NameText { get; set; } = "";

    /// <summary>Known persons that fit what is typed, best first. Enter takes the first.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<PersonDto> Suggestions { get; set; } = [];

    partial void OnNameTextChanged(string value) => Suggest();

    private void Suggest()
    {
        var typed = NameText.Trim();
        Suggestions = typed.Length == 0 ? [.. _persons.Take(8)]
            : [.. _persons.Where(p => p.Name.StartsWith(typed, StringComparison.CurrentCultureIgnoreCase))
                .Concat(_persons.Where(p => !p.Name.StartsWith(typed, StringComparison.CurrentCultureIgnoreCase)
                    && p.Name.Contains(typed, StringComparison.CurrentCultureIgnoreCase))).Take(8)];
    }

    partial void OnSelectedRunChanged(RunRow? value)
    {
        if (value?.Run.Id != _loadedRun) _ = RefreshAsync();
    }

    partial void OnOnlyUnjudgedChanged(bool value) => Show(keep: Current);

    partial void OnCurrentChanged(FaceTileViewModel? oldValue, FaceTileViewModel? newValue)
    {
        if (oldValue is not null) oldValue.IsCurrent = false;
        if (newValue is not null) newValue.IsCurrent = true;
        if (newValue is null) CurrentPicture = null;
        else if (oldValue?.Asset.Id != newValue.Asset.Id)
            CurrentPicture = pictures.GetAsync(newValue.Asset, ImageSize.View, problem => Error = problem);
        ShowBoxes();
        OnPropertyChanged(nameof(CurrentRow));
    }

    private void ShowBoxes() => CurrentBoxes = Current is not { } current ? []
        : [.. _all.Where(tile => tile.Asset.Id == current.Asset.Id).Select(tile => new BoxMark(
            tile.Region.Box![0], tile.Region.Box[1], tile.Region.Box[2], tile.Region.Box[3],
            tile.Caption, Verified: !tile.IsGuess, Rejected: tile.IsNotFace, Current: ReferenceEquals(tile, current)))];

    // No asking again while this place is open: the list must not move under the hands. F5 asks again.
    public void Enter() => _ = RefreshAsync();

    public void Leave()
    {
    }

    [RelayCommand]
    public async Task RefreshAsync()
    {
        try
        {
            var runs = await client.RunsAsync();
            if (!runs.Select(r => r.Id).SequenceEqual(Runs.Select(r => r.Run.Id)))
            {
                var selected = SelectedRun?.Run.Id;
                Runs.Clear();
                foreach (var run in runs) Runs.Add(new RunRow(run));
                _loadedRun = selected;   // do not load twice: the pick below is followed by the load further down
                SelectedRun = Runs.FirstOrDefault(row => row.Run.Id == selected) ?? Runs.FirstOrDefault();
            }
            _persons = await client.PersonsAsync();
            Suggest();
            if (SelectedRun is not { } row)
            {
                _all = [];
                _loadedRun = null;
                Show();
                Summary = "There is no run yet. Start one in the Runs place.";
                return;
            }

            var review = await client.ReviewAsync(row.Run.Id);
            _loadedRun = row.Run.Id;
            _done.Clear();
            // The least certain first: that is where a tool is most often wrong. What was drawn by hand comes last.
            _all = [.. review.Items.Where(item => item.Region.Box is { Count: 4 })
                .OrderBy(item => item.Score ?? double.MaxValue).ThenBy(item => item.Asset.Id).ThenBy(item => item.FindingId)
                .Select(item => new FaceTileViewModel(item, pictures, tile => Current = tile))];
            Show();
            Error = null;
        }
        catch (MosaicApiException e)
        {
            Error = e.Message;
        }
    }

    public void SetGridWidth(double width)
    {
        var columns = Math.Max(1, (int)(width / TileSize));
        if (columns == _columns) return;
        _columns = columns;
        Rows = [.. _shown.Chunk(_columns).Select(chunk => new FaceRow(chunk))];
        OnPropertyChanged(nameof(CurrentRow));
    }

    /// <summary>Lays the grid out again. Only called on purpose (load, filter): judging never moves the tiles.</summary>
    private void Show(FaceTileViewModel? keep = null)
    {
        _shown = OnlyUnjudged ? [.. _all.Where(tile => tile.IsGuess || ReferenceEquals(tile, keep))] : _all;
        Rows = [.. _shown.Chunk(_columns).Select(chunk => new FaceRow(chunk))];
        Current = keep is not null && _shown.Contains(keep) ? keep : _shown.FirstOrDefault();
        Count();
    }

    private void Count()
    {
        var faces = _all.Count(tile => tile.IsFace);
        var notFaces = _all.Count(tile => tile.IsNotFace);
        Summary = _all.Count == 0
            ? (SelectedRun is null ? "Pick a run." : "This run has found no face (yet).")
            : string.Create(CultureInfo.InvariantCulture,
                $"{faces + notFaces} of {_all.Count} judged: {faces} faces, {notFaces} not faces.   {_all.Count(tile => tile.Person is not null)} named.   {_all.Count(tile => tile.FindingId is null)} drawn by hand.");
        OnPropertyChanged(nameof(CurrentTitle));
    }

    // ---- the keys ----

    /// <summary>"Yes, a face." Then on to the next.</summary>
    [RelayCommand]
    private Task ConfirmAsync() => JudgeAsync(FactAnswer.Yes);

    /// <summary>"No, not a face." Then on to the next.</summary>
    [RelayCommand]
    private Task RejectAsync() => JudgeAsync(FactAnswer.No);

    private async Task JudgeAsync(string answer)
    {
        if (Current is not { } tile) return;
        await GuardAsync(async () =>
        {
            long? judgement = null, person = null;
            if (tile.Judgement?.Answer != answer)
            {
                tile.Judgement = await AddAsync(tile, FactKind.Face, answer, null, tile.Judgement?.Id);
                judgement = tile.Judgement.Id;
            }
            // What is not a face is nobody: a name given before is taken back.
            if (answer == FactAnswer.No && tile.Person is { } named)
            {
                await client.WithdrawFactAsync(named.Id);
                tile.Person = null;
            }
            if (judgement is not null) _done.Add(new Done(tile, judgement, person, false));
            Step(1);
        });
    }

    /// <summary>"This is …": the first suggestion, or a new person with the typed name. Says "a face" too.</summary>
    [RelayCommand]
    private async Task NameAsync()
    {
        var typed = NameText.Trim();
        if (Current is not { } tile || typed.Length == 0) return;
        await GuardAsync(async () =>
        {
            var who = _persons.FirstOrDefault(p => string.Equals(p.Name, typed, StringComparison.CurrentCultureIgnoreCase))
                ?? Suggestions.FirstOrDefault();
            if (who is null)
            {
                who = await client.CreatePersonAsync(typed);
                _persons = [.. _persons.Append(who).OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)];
            }
            await GiveNameAsync(tile, who);
        });
    }

    /// <summary>Always a new person, also when a known name fits what is typed (two people with the same first name).</summary>
    [RelayCommand]
    private async Task NameNewAsync()
    {
        var typed = NameText.Trim();
        if (Current is not { } tile || typed.Length == 0) return;
        await GuardAsync(async () =>
        {
            var who = await client.CreatePersonAsync(typed);
            _persons = [.. _persons.Append(who).OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)];
            await GiveNameAsync(tile, who);
        });
    }

    private async Task GiveNameAsync(FaceTileViewModel tile, PersonDto who)
    {
        long? judgement = null, person = null;
        if (!tile.IsFace)
        {
            tile.Judgement = await AddAsync(tile, FactKind.Face, FactAnswer.Yes, null, tile.Judgement?.Id);
            judgement = tile.Judgement.Id;
        }
        if (tile.Person?.Person?.Id != who.Id)
        {
            tile.Person = await AddAsync(tile, FactKind.Person, FactAnswer.Yes, who.Id, tile.Person?.Id);
            person = tile.Person.Id;
        }
        if (judgement is not null || person is not null) _done.Add(new Done(tile, judgement, person, false));
        NameText = "";
        Step(1);
    }

    private Task<FactDto> AddAsync(FaceTileViewModel tile, string kind, string answer, long? personId, long? replaces) =>
        client.AddFactAsync(new CreateFactRequest(tile.Asset.Id, kind, answer,
            tile.FindingId is null ? tile.Region : null, personId, replaces, tile.FindingId));

    /// <summary>Takes back what the last answer added. The place is then unjudged again (and can be judged anew).</summary>
    [RelayCommand]
    private async Task UndoAsync()
    {
        if (_done.Count == 0) return;
        var last = _done[^1];
        await GuardAsync(async () =>
        {
            if (last.PersonFact is { } person)
            {
                await client.WithdrawFactAsync(person);
                last.Tile.Person = null;
            }
            if (last.JudgementFact is { } judgement)
            {
                await client.WithdrawFactAsync(judgement);
                last.Tile.Judgement = null;
            }
            _done.RemoveAt(_done.Count - 1);
            if (last.Added)
            {
                // A face drawn by hand that is taken back is no longer there at all.
                // The other tiles stay where they are; the face before it becomes the current one.
                var at = _shown.IndexOf(last.Tile);
                _all.Remove(last.Tile);
                _shown = [.. _shown.Where(tile => !ReferenceEquals(tile, last.Tile))];
                Rows = [.. _shown.Chunk(_columns).Select(chunk => new FaceRow(chunk))];
                if (ReferenceEquals(Current, last.Tile) || Current is null)
                    Current = _shown.Count == 0 ? null : _shown[Math.Clamp(at - 1, 0, _shown.Count - 1)];
            }
            else if (_shown.Contains(last.Tile)) Current = last.Tile;
            ShowBoxes();
            Count();
        });
    }

    /// <summary>A face the tool missed, drawn on the photo by hand: "a face here".</summary>
    [RelayCommand]
    private async Task DrawnAsync(BoxMark box)
    {
        if (Current is not { } beside) return;
        await GuardAsync(async () =>
        {
            var region = new RegionDto([Math.Round(box.X, 5), Math.Round(box.Y, 5), Math.Round(box.Width, 5), Math.Round(box.Height, 5)]);
            var fact = await client.AddFactAsync(new CreateFactRequest(beside.Asset.Id, FactKind.Face, FactAnswer.Yes, region));
            var tile = new FaceTileViewModel(new ReviewItemDto(null, beside.Asset, region, null, fact, null), pictures, picked => Current = picked);
            _all.Insert(_all.IndexOf(beside) + 1, tile);
            _done.Add(new Done(tile, fact.Id, null, true));
            // It takes its place right after the face it was drawn beside, and is the current one: ready to be named.
            _shown = OnlyUnjudged ? [.. _shown.Take(_shown.IndexOf(beside) + 1), tile, .. _shown.Skip(_shown.IndexOf(beside) + 1)] : _all;
            Rows = [.. _shown.Chunk(_columns).Select(chunk => new FaceRow(chunk))];
            Current = tile;
            Count();
        });
    }

    [RelayCommand]
    private void Move(string direction) => Step(direction switch
    {
        "next" => 1, "previous" => -1, "down" => _columns, "up" => -_columns, _ => 0,
    });

    private void Step(int by)
    {
        ShowBoxes();
        Count();
        if (Current is not { } tile) return;
        var index = _shown.IndexOf(tile) + by;
        if (index >= 0 && index < _shown.Count) Current = _shown[index];
    }

    [RelayCommand]
    private void DismissError() => Error = null;

    private async Task GuardAsync(Func<Task> action)
    {
        if (_busy) return;   // a key held down must not answer twice for one face
        _busy = true;
        try
        {
            Error = null;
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
}
