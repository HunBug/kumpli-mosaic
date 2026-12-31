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

    /// <summary>When two runs are gone through together: who found this (see <see cref="ComparedSide"/>). Otherwise null.</summary>
    public string? Side { get; } = item.Side;

    /// <summary>The group the grouping put this face in (0 is the largest), or null.</summary>
    public int? Group { get; } = item.Group;

    /// <summary>When two groupings are held against each other: the other one puts this face differently.</summary>
    public bool GroupDiffers { get; } = item.GroupDiffers;

    public string? GroupText => Group is { } g ? string.Create(CultureInfo.InvariantCulture, $"g{g + 1}") + (GroupDiffers ? " ≠" : "")
        : GroupDiffers ? "≠" : null;

    /// <summary>"This one does not belong to its group": said with X. A name given to the group passes it by,
    /// and it is written down that this face is not that person.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Caption))]
    public partial bool TakenOut { get; set; }

    public Task<Bitmap?> Crop => _crop ??= pictures.GetCropAsync(Asset, Region.Box!, problem => Problem = problem);

    [ObservableProperty]
    public partial string? Problem { get; set; }

    /// <summary>The fact that says "a face", "not a face" or "ignore". Null: still only the tool's guess.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsGuess), nameof(IsFace), nameof(IsNotFace), nameof(IsIgnored), nameof(IsDimmed), nameof(Caption),
        nameof(IsGuessOfBoth), nameof(IsGuessOfFirst), nameof(IsGuessOfSecond))]
    public partial FactDto? Judgement { get; set; } = item.Judgement;

    /// <summary>The fact that says who it is.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Caption))]
    public partial FactDto? Person { get; set; } = item.Person;

    /// <summary>The persons a person has said this face is not.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Caption))]
    public partial IReadOnlyList<PersonDto> NotPersons { get; set; } = item.NotPersons ?? [];

    /// <summary>When the faces that look like one person are listed: how far this one is from that person's named faces.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Caption))]
    public partial double? Likeness { get; set; }

    public bool IsNot(PersonDto who) => NotPersons.Any(person => person.Id == who.Id);

    [ObservableProperty]
    public partial bool IsCurrent { get; set; }

    public bool IsGuess => Judgement is null;
    public bool IsFace => Judgement?.Answer == FactAnswer.Yes;
    public bool IsNotFace => Judgement?.Answer == FactAnswer.No;
    public bool IsIgnored => Judgement?.Answer == FactAnswer.Ignore;
    public bool IsDimmed => IsNotFace || IsIgnored;

    /// <summary>A difference of two runs: only one of them has it.</summary>
    public bool IsOneSided => Side is ComparedSide.First or ComparedSide.Second;

    // The colour of a guess says who guessed it, as in Compare: amber both (or the one run), blue first, pink second.
    public bool IsGuessOfBoth => IsGuess && !IsOneSided;
    public bool IsGuessOfFirst => IsGuess && Side == ComparedSide.First;
    public bool IsGuessOfSecond => IsGuess && Side == ComparedSide.Second;

    /// <summary>How large it is in its photo: the longer side of the box, as a part of the photo.</summary>
    public double Size => Math.Max(Region.Box![2], Region.Box[3]);

    /// <summary>The folder the photo is in: faces of one folder are of one occasion.</summary>
    public string Folder => Asset.Folder ?? "";

    public string ScoreText => Score is { } score ? score.ToString("0.00", CultureInfo.InvariantCulture) : "";

    public string SideText => Side switch { ComparedSide.First => "only 1st ", ComparedSide.Second => "only 2nd ", ComparedSide.Both => "both ", _ => "" };

    public string Caption => TakenOut && Person is null ? "taken out" : Person?.Person?.Name
        ?? (IsNotFace ? "not a face" : IsIgnored ? "ignored" : NotPersons.Count > 0 ? "not " + NotPersons[^1].Name
            : FindingId is null ? "drawn by hand"
            : Likeness is { } far ? string.Create(CultureInfo.InvariantCulture, $"≈ {far:0.00}") : SideText + ScoreText);

    [RelayCommand]
    private void Select() => select(this);
}

public sealed record FaceRow(IReadOnlyList<FaceTileViewModel> Tiles);

/// <summary>A person to look through the named faces of. No person: everyone, the usual list.</summary>
public sealed partial class PersonChoice(PersonDto? person, int faces) : ObservableObject
{
    public PersonDto? Person { get; } = person;

    /// <summary>How many faces in the list have this name.</summary>
    public int Faces { get; } = faces;

    /// <summary>How many faces without a name look like this person and wait for an answer. Null: not counted yet.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LikeTitle))]
    public partial int? Open { get; set; }

    public string Title => Person is null ? "(everyone)" : $"{Person.Name}  ({Faces})";

    /// <summary>The same person in the "looks like" picker, with how many faces wait there.</summary>
    public string LikeTitle => Person is null ? "(nobody)" : Open is { } open ? $"{Person.Name}  ({open} to check)" : $"{Person.Name}  (…)";
}

/// <summary>One grouping of a run, as the picker shows it.</summary>
public sealed record GroupingChoice(GroupingDto Grouping)
{
    public string Method => Grouping.Method == GroupMethod.Whispers ? "whispers" : "density";

    public string Title => string.Create(CultureInfo.InvariantCulture,
        $"#{Grouping.Run.Id}  {Method}  {Grouping.MaxDistance:0.##} / {Grouping.MinFaces}   {Grouping.Groups} groups, largest {Grouping.Largest}");

    /// <summary>The grouping in a line: its sizes, and how it did on the faces a person has named.</summary>
    public string Line => string.Create(CultureInfo.InvariantCulture,
        $"#{Grouping.Run.Id} {Method}: {Grouping.Groups} groups, {Grouping.Grouped} faces in one, the largest {Grouping.Largest}") +
        (Grouping.MinSize > 0 ? string.Create(CultureInfo.InvariantCulture, $" (faces from {Grouping.MinSize * 100:0.#} % of the photo)") : "") +
        (Grouping.Right + Grouping.WronglyJoined + Grouping.WronglySplit == 0 ? ".   Nothing named yet to judge it by."
            : string.Create(CultureInfo.InvariantCulture, $".   On named faces, pairs: {Grouping.Right} right, {Grouping.WronglyJoined} wrongly joined, {Grouping.WronglySplit} wrongly split."));
}

/// <summary>A name on offer under the name box. Its number is the key that takes it.</summary>
/// <param name="Distance">Set when it is a guess from the face itself ("looks like"): how far the nearest named face of that person is.</param>
/// <param name="Picked">The one Enter takes: the first, or the one the arrow keys went to.</param>
public sealed record NameSuggestion(int Number, PersonDto Person, double? Distance = null, bool Picked = false)
{
    public string Name => Person.Name;
    public bool IsGuess => Distance is not null;
    public string Text => Distance is { } d ? string.Create(CultureInfo.InvariantCulture, $"{Number}  {Name}  {d:0.00}") : $"{Number}  {Name}";
}

/// <summary>
/// The Verify place: go through what a run found, or what two runs disagree on, and say what is true. Every
/// answer is a fact; facts are only ever added, so "undo" and "change my mind" add facts too.
/// </summary>
public sealed partial class VerifyViewModel(MosaicClient client, PictureCache pictures, BoxFilter? sizes = null) : ViewModelBase, IPlace
{
    public override IReadOnlyList<Tip> Tips { get; } =
    [
        new("Y / Enter", "a face"),
        new("N / Del", "not a face"),
        new("Q", "ask about one name: type or pick it, Enter. Then for each face: Y it is they, N not they, F not a face, I ignore, Space later; Shift+Y all the rest of the group; Esc ends"),
        new("F", "not a face (also while a name is asked about)"),
        new("I", "ignore: counts for nothing, not asked again"),
        new("Shift+N", "the rest of this photo: none is a face"),
        new("Shift+I", "the rest of this photo: ignore"),
        new("Space / →", "skip to the next"),
        new("← / Backspace", "back"),
        new("↑ ↓", "a row up or down"),
        new("U / Z", "undo the last answer"),
        new("P / F2", "type a name; the known names are below, the likeliest first; ↓ ↑ pick one, Enter takes it; Ctrl+Enter always a new person; Esc leaves"),
        new("1 … 9", "the name with that number below the name box; first come the persons the face looks like"),
        new("Shift+1 … 9", "that name for the whole group"),
        new("G", "group the faces of the run with the method picked; faces the slider hides are left out"),
        new("X", "take this face out of its group: the group's name passes it by (X again puts it back); on a named face: the name is wrong, take it back"),
        new("Named: a person", "only the faces with that name, to check them; X on a wrong one"),
        new("Looks like: a person", "the faces without a name that look like that person, the likeliest first; Y it is they, N not they"),
        new("Ctrl+click a box", "that face, and the name box opens for it"),
        new("A", "also in this photo: a person who is there with no face to be seen (from behind, covered); type or pick the name, Enter. Click the name to take it back"),
        new("Two faces in one box", "F (not a face), then drag a box on each face in the photo"),
        new("PgDn / PgUp", "next / previous group"),
        new("Shift+Enter in the name", "the name goes to the whole group (take the odd ones out first with N, I or their own name)"),
        new("Click a box on the photo", "judge that one"),
        new("Drag on the photo", "draw a face: over a guess it corrects the box, elsewhere it is a missed face"),
        new("Slider: smallest face", "hides smaller boxes from the list and the photo; they stay unjudged"),
        new("O", "other boxes on / off"),
        new("F5", "load again"),
        new("J in Compare", "brings the differences of two runs here"),
        .. PictureLook.Tips,
    ];

    public const double TileSize = 116;

    /// <summary>What one answer did to one face: the facts it added.</summary>
    /// <param name="Not">Set when the person fact says "not this person".</param>
    private sealed record Change(FaceTileViewModel Tile, long? JudgementFact, long? PersonFact, PersonDto? Not = null);

    /// <summary>What one key press did, so it can be taken back as a whole.</summary>
    private sealed record Done(IReadOnlyList<Change> Changes, bool Added);

    private List<FaceTileViewModel> _all = [];
    private List<FaceTileViewModel> _scope = [];
    private List<FaceTileViewModel> _shown = [];

    // Kept beside the lists so that a key press costs the same with a hundred faces and with a hundred thousand.
    private Dictionary<FaceTileViewModel, int> _place = [];                 // where a tile is in _shown
    private Dictionary<long, List<FaceTileViewModel>> _byAsset = [];        // the tiles of a photo, in the order of _all
    private Dictionary<int, int> _groupSize = [];                           // faces of a group, of all
    private Dictionary<int, List<FaceTileViewModel>> _groupScope = [];      // faces of a group that are large enough to be listed

    /// <summary>How long a face must stay the current one before the server is asked about it.</summary>
    private static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(120);

    private int At(FaceTileViewModel tile) => _place.GetValueOrDefault(tile, -1);

    /// <summary>Lays the shown tiles out in rows and notes where each is.</summary>
    private void Lay()
    {
        _place = new Dictionary<FaceTileViewModel, int>(_shown.Count, ReferenceEqualityComparer.Instance);
        for (var i = 0; i < _shown.Count; i++) _place[_shown[i]] = i;
        Rows = [.. _shown.Chunk(_columns).Select(chunk => new FaceRow(chunk))];
    }

    /// <summary>Notes which tiles belong to which photo and group. After every change of what is in _all or _scope.</summary>
    private void Index()
    {
        _byAsset = [];
        _groupSize = [];
        foreach (var tile in _all)
        {
            if (!_byAsset.TryGetValue(tile.Asset.Id, out var photo)) _byAsset[tile.Asset.Id] = photo = [];
            photo.Add(tile);
            if (tile.Group is { } g) _groupSize[g] = _groupSize.GetValueOrDefault(g) + 1;
        }
        _groupScope = [];
        foreach (var tile in _scope)
        {
            if (tile.Group is not { } g) continue;
            if (!_groupScope.TryGetValue(g, out var group)) _groupScope[g] = group = [];
            group.Add(tile);
        }
    }

    private IReadOnlyList<FaceTileViewModel> OfPhoto(long assetId) => _byAsset.GetValueOrDefault(assetId) ?? [];
    private List<FaceTileViewModel> _onPhoto = [];
    private List<PersonDto> _persons = [];
    private readonly List<Done> _done = [];
    private int _columns = 5;
    private (long Run, long Other, long? Asset)? _asked;
    private long? _wantedGrouping;
    private bool _busy;
    private bool _picking;
    private bool _refreshing;
    private bool _again;

    public ObservableCollection<RunRow> Runs { get; } = [];

    [ObservableProperty]
    public partial RunRow? SelectedRun { get; set; }

    /// <summary>A second run to go through together with the first: then the list is what the two disagree on.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPair))]
    public partial RunRow? Other { get; set; }

    public bool IsPair => Other is not null && Other.Run.Id != SelectedRun?.Run.Id;

    [ObservableProperty]
    public partial IReadOnlyList<FaceRow> Rows { get; set; } = [];

    public IReadOnlyList<string> ShowOptions { get; } = ["To do", "Judged", "All", "No name yet"];

    /// <summary>0: what nobody has judged yet. 1: what is judged. 2: everything. 3: faces (or guesses) nobody has named.</summary>
    [ObservableProperty]
    public partial int ShowIndex { get; set; }

    /// <summary>With two runs: leave out what both found, the list is only the differences.</summary>
    [ObservableProperty]
    public partial bool OnlyDifferences { get; set; } = true;

    /// <summary>Faces smaller than this are left out of the list (crowds). They stay guesses and count for nothing.</summary>
    public BoxFilter Sizes { get; } = sizes ?? new BoxFilter();

    public IReadOnlyList<string> OrderOptions { get; } =
        ["Least certain first", "Photo by photo", "Group by group", "Largest faces first", "Group by group, folder by folder"];

    /// <summary>The persons with named faces in the list, to look through one person's faces. The first is "everyone".</summary>
    public ObservableCollection<PersonChoice> People { get; } = [];

    /// <summary>
    /// Every person there is, for "looks like": the named faces that are compared with may be in any run, so a
    /// person named on another year's photos can be looked for here. The first is "nobody".
    /// </summary>
    public ObservableCollection<PersonChoice> Likes { get; } = [];

    /// <summary>Only the faces named this person are shown, whatever "Show" says: to check the names given.</summary>
    [ObservableProperty]
    public partial PersonChoice? SelectedPerson { get; set; }

    partial void OnSelectedPersonChanged(PersonChoice? value)
    {
        // Only that person's faces: the face one was on does not stay in sight here, it would look like one of them.
        if (!_picking) Show(keep: value?.Person is null ? Current : null);
    }

    /// <summary>
    /// "Where else is this person?" The list is the faces with no name that look like the named faces of this
    /// person, the likeliest first, and the question "is this they?" is on for all of them.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLooking))]
    public partial PersonChoice? LikePerson { get; set; }

    public bool IsLooking => LikePerson?.Person is not null;

    private Dictionary<long, double> _likeness = [];
    private int _countRound;

    /// <summary>A face that would be asked about for this person: looks like them, has no name and no answer against it.</summary>
    private bool OpenFor(FaceTileViewModel tile, PersonDto who) => InScope(tile) && tile.Person is null && !tile.IsDimmed && !tile.IsNot(who);

    /// <summary>
    /// Asks the server, for every person in the picker, how many faces look like them and still wait. In the
    /// background, so nothing waits for it. A new load asks again.
    /// </summary>
    private async Task CountOpenAsync()
    {
        var round = ++_countRound;
        if (SelectedRun is not { } run || IsPair) return;
        try
        {
            var counts = (await client.OpenCountsAsync(run.Run.Id, Sizes.MinPercent / 100)).ToDictionary(count => count.Person.Id, count => count.Open);
            if (round != _countRound) return;   // loaded again meanwhile: that load asks anew
            foreach (var choice in Likes.Where(choice => choice.Person is not null))
                if (!(IsLooking && ReferenceEquals(choice, LikePerson))) choice.Open = counts.GetValueOrDefault(choice.Person!.Id);
        }
        catch (MosaicApiException)
        {
            // Only numbers in a picker: the next load asks again.
        }
    }

    partial void OnLikePersonChanged(PersonChoice? value)
    {
        if (!_picking) _ = LookAsync();
    }

    /// <summary>Asks which faces look like the person picked, and lists them; with nobody picked, the usual list again.</summary>
    private async Task LookAsync()
    {
        var who = LikePerson?.Person;
        try
        {
            _likeness = who is not null && SelectedRun is { } run
                ? (await client.LooksLikeAsync(run.Run.Id, who.Id)).ToDictionary(like => like.FindingId, like => like.Distance) : [];
        }
        catch (MosaicApiException e)
        {
            (_likeness, Error) = ([], e.Message);
        }
        if (LikePerson?.Person?.Id != who?.Id) return;   // another one was picked meanwhile
        foreach (var tile in _all) tile.Likeness = tile.FindingId is { } id && _likeness.TryGetValue(id, out var far) ? far : null;
        if (who is null)
        {
            if (_askedEverywhere) StopAsking();
        }
        else
        {
            _picking = true;
            SelectedPerson = People.FirstOrDefault();
            _picking = false;
            (_askedEverywhere, _askedGroup, AskNote, Asked) = (true, null, null, who);
        }
        Sort();
        Show();
        if (who is not null && _shown.Count == 0) AskNote = $"No face without a name looks like {who.Name} (any more). Name a few more of them, or pick (nobody).";
    }

    private void ListPeople()
    {
        var (chosen, like) = (SelectedPerson?.Person?.Id, LikePerson?.Person?.Id);
        var faces = _all.Where(tile => tile.Person?.Person is not null).GroupBy(tile => tile.Person!.Person!.Id).ToDictionary(g => g.Key, g => g.Count());
        _picking = true;
        try
        {
            People.Clear();
            People.Add(new PersonChoice(null, 0));
            foreach (var person in _persons.Where(p => faces.ContainsKey(p.Id))) People.Add(new PersonChoice(person, faces[person.Id]));
            SelectedPerson = People.FirstOrDefault(choice => choice.Person?.Id == chosen) ?? People[0];
            var counted = Likes.Where(choice => choice.Person is not null).ToDictionary(choice => choice.Person!.Id, choice => choice.Open);
            Likes.Clear();
            Likes.Add(new PersonChoice(null, 0));
            // The number of the last count stays until the new one is there, so the picker does not flicker.
            foreach (var person in _persons) Likes.Add(new PersonChoice(person, faces.GetValueOrDefault(person.Id)) { Open = counted.GetValueOrDefault(person.Id) });
            LikePerson = Likes.FirstOrDefault(choice => choice.Person?.Id == like) ?? Likes[0];
        }
        finally
        {
            _picking = false;
        }
    }

    /// <summary>The groupings made of the run, the newest first.</summary>
    public ObservableCollection<GroupingChoice> Groupings { get; } = [];

    /// <summary>The grouping whose groups are shown.</summary>
    [ObservableProperty]
    public partial GroupingChoice? SelectedGrouping { get; set; }

    /// <summary>A second grouping to hold the first against: faces the two put differently are marked with ≠.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsGroupPair))]
    public partial GroupingChoice? OtherGrouping { get; set; }

    public bool IsGroupPair => OtherGrouping is not null && OtherGrouping.Grouping.Run.Id != SelectedGrouping?.Grouping.Run.Id;

    public bool HasGroupings => Groupings.Count > 0;

    /// <summary>With two groupings: only the faces they put differently.</summary>
    [ObservableProperty]
    public partial bool OnlyGroupDiffers { get; set; }

    public IReadOnlyList<string> GroupMethods { get; } = ["Density", "Whispers"];

    /// <summary>The method G groups with: 0 density (DBSCAN), 1 Chinese whispers.</summary>
    [ObservableProperty]
    public partial int GroupMethodIndex { get; set; }

    partial void OnSelectedGroupingChanged(GroupingChoice? value) => PickChanged();

    partial void OnOtherGroupingChanged(GroupingChoice? value) => PickChanged();

    partial void OnOnlyGroupDiffersChanged(bool value) => Filter();

    [RelayCommand]
    private void OneGrouping() => OtherGrouping = null;

    /// <summary>What the last grouping gave, in words.</summary>
    [ObservableProperty]
    public partial string? GroupNote { get; set; }

    [ObservableProperty]
    public partial int OrderIndex { get; set; }

    /// <summary>Draw the other boxes of the photo too (thin), or only the one in question.</summary>
    [ObservableProperty]
    public partial bool ShowOthers { get; set; } = true;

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

    /// <summary>The faces of that photo; the current one lit.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<BoxMark> CurrentBoxes { get; set; } = [];

    public string CurrentTitle => Current is not { } tile ? ""
        : $"{At(tile) + 1} of {_shown.Count}   {(tile.Folder.Length > 0 ? tile.Folder + "/" : "")}{tile.Asset.FileName}   {Who(tile)}{tile.ScoreText}{InGroup(tile)}".TrimEnd();

    private string InGroup(FaceTileViewModel tile) => tile.Group is not { } g ? ""
        : string.Create(CultureInfo.InvariantCulture, $"   group {g + 1}: {_groupSize.GetValueOrDefault(g)} faces");

    private string Who(FaceTileViewModel tile) => tile.Side switch
    {
        ComparedSide.First when SelectedRun is { } run => $"only #{run.Run.Id} {run.Run.Tool}  ",
        ComparedSide.Second when Other is { } run => $"only #{run.Run.Id} {run.Run.Tool}  ",
        ComparedSide.Both => "both  ",
        _ => tile.FindingId is null ? "drawn by hand" : "",
    };

    /// <summary>The row of the grid the current face is in, so the view can keep it in sight.</summary>
    public int CurrentRow => Current is { } tile && At(tile) is >= 0 and var index ? index / _columns : 0;

    // ---- naming ----

    [ObservableProperty]
    public partial string NameText { get; set; } = "";

    /// <summary>Known persons that fit what is typed, best first. Enter takes the first.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<NameSuggestion> Suggestions { get; set; } = [];

    /// <summary>Who the current face looks like, from the faces already named. Asked for each face.</summary>
    private List<WhoDto> _looksLike = [];

    partial void OnNameTextChanged(string value) => Suggest();

    private int _pick;

    private void Suggest(int pick = 0)
    {
        var typed = NameText.Trim();
        bool Starts(PersonDto p) => p.Name.StartsWith(typed, StringComparison.CurrentCultureIgnoreCase);
        // The names that fit what is typed (all of them when nothing is), without those the face is said not to be.
        var fitting = _persons.Where(p => typed.Length == 0 ? Current?.IsNot(p) != true : p.Name.Contains(typed, StringComparison.CurrentCultureIgnoreCase)).ToList();
        // Sorted by likeness: first the persons whose named faces the face looks like, the nearest first. Then
        // the rest: persons with no named face to compare with, by name (what starts with the typed text first).
        var likeness = _looksLike.Select((who, i) => (who, i)).ToDictionary(pair => pair.who.Person.Id, pair => (Order: pair.i, pair.who));
        var offered = fitting.Where(p => likeness.ContainsKey(p.Id)).OrderBy(p => likeness[p.Id].Order)
            .Concat(fitting.Where(p => !likeness.ContainsKey(p.Id)).OrderBy(p => typed.Length > 0 && !Starts(p)))
            .Take(9).ToList();
        _pick = Math.Clamp(pick, 0, Math.Max(0, offered.Count - 1));
        // Only a near one is shown as a guess (green, with its distance); the others are only sorted.
        Suggestions = [.. offered.Select((p, i) => new NameSuggestion(i + 1, p,
            likeness.TryGetValue(p.Id, out var like) && like.who.Near ? like.who.Distance : null, i == _pick))];
    }

    /// <summary>↓ ↑ in the name box: the next or the previous name on offer becomes the one Enter takes.</summary>
    [RelayCommand]
    private void PickName(string direction)
    {
        if (Suggestions.Count > 0) Suggest((_pick + (direction == "previous" ? Suggestions.Count - 1 : 1)) % Suggestions.Count);
    }

    /// <summary>
    /// The person meant by the name box: the name the arrows went to; else the known person with exactly the
    /// typed name; else the first on offer; else a new person with the typed name.
    /// </summary>
    /// <param name="emptyTakesFirst">With nothing typed, take the name picked below all the same.</param>
    private async Task<PersonDto?> MeantAsync(bool emptyTakesFirst)
    {
        var typed = NameText.Trim();
        var picked = Suggestions.ElementAtOrDefault(_pick)?.Person;
        if (typed.Length == 0) return emptyTakesFirst || _pick > 0 ? picked : null;
        var who = (_pick > 0 ? picked : null)
            ?? _persons.FirstOrDefault(p => string.Equals(p.Name, typed, StringComparison.CurrentCultureIgnoreCase))
            ?? picked;
        if (who is not null) return who;
        who = await client.CreatePersonAsync(typed);
        _persons = [.. _persons.Append(who).OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)];
        return who;
    }

    // ---- asking about one name ----

    /// <summary>The name in question: while it is set, Y says "it is they" and N "it is not they".</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAsking), nameof(AskText), nameof(YesLabel), nameof(NoLabel))]
    public partial PersonDto? Asked { get; set; }

    /// <summary>The group the name is asked about (null: the faces in no group).</summary>
    private int? _askedGroup;

    /// <summary>The name is asked about for every face in the list, not for one group ("looks like").</summary>
    private bool _askedEverywhere;

    public bool IsAsking => Asked is not null;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AskText))]
    public partial string? AskNote { get; set; }

    public string AskText => Asked is not { } who ? ""
        : $"Is this {who.Name}?" + (AskNote is null ? "" : "\n" + AskNote);

    public string YesLabel => Asked is { } who ? $"Yes, {who.Name} (Y)" : "Face (Y)";

    public string NoLabel => Asked is { } who ? $"Not {who.Name} (N)" : "Not a face (N)";

    /// <summary>The name box is open to choose the name to ask about (Q), not to name the current face (P).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NameHint))]
    public partial bool ChoosingAsked { get; set; }

    /// <summary>The name box is open to say who else is in the photo with no face seen (A).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NameHint))]
    public partial bool ChoosingPresent { get; set; }

    /// <summary>The persons said to be in the current photo with no face of theirs seen.</summary>
    public ObservableCollection<FactDto> Present { get; } = [];

    public bool HasPresent => Present.Count > 0;

    private async Task ShowPresentAsync(FaceTileViewModel? tile)
    {
        var facts = new List<FactDto>();
        try
        {
            if (tile is not null)
            {
                await Task.Delay(Settle);
                if (Current?.Asset.Id != tile.Asset.Id) return;
            }
            if (tile is not null) facts = [.. (await client.FactsAsync(tile.Asset.Id)).Where(fact => fact is { Kind: FactKind.Present, Answer: FactAnswer.Yes })];
        }
        catch (MosaicApiException)
        {
            // Shown again with the next photo; the faces can be judged without it.
        }
        if (Current?.Asset.Id != tile?.Asset.Id) return;   // another photo by now
        Present.Clear();
        foreach (var fact in facts) Present.Add(fact);
        OnPropertyChanged(nameof(HasPresent));
    }

    /// <summary>Enter in the name box after A: this person is in the photo, though no face of theirs is seen.</summary>
    [RelayCommand]
    private async Task AddPresentAsync()
    {
        ChoosingPresent = false;
        if (Current is not { } tile) return;
        await GuardAsync(async () =>
        {
            if (await MeantAsync(emptyTakesFirst: false) is not { } who) return;
            NameText = "";
            if (Present.Any(fact => fact.Person?.Id == who.Id)) return;
            Present.Add(await client.AddFactAsync(new CreateFactRequest(tile.Asset.Id, FactKind.Present, FactAnswer.Yes, PersonId: who.Id)));
            OnPropertyChanged(nameof(HasPresent));
        });
    }

    /// <summary>A click on such a name: taken back.</summary>
    [RelayCommand]
    private async Task RemovePresentAsync(FactDto fact)
    {
        await GuardAsync(async () =>
        {
            await client.WithdrawFactAsync(fact.Id);
            Present.Remove(fact);
            OnPropertyChanged(nameof(HasPresent));
        });
    }

    public string NameHint => ChoosingPresent ? "Who else is in this photo (no face seen)? Type or ↓ ↑, Enter"
        : ChoosingAsked
        ? "Ask about whom? Type or ↓ ↑, Enter (empty: the first below)"
        : "Who is it? Press P, type or ↓ ↑, Enter (Shift+Enter: the whole group)";

    /// <summary>Enter in the name box after Q: this name is the one asked about from here on. Nothing is written yet.</summary>
    [RelayCommand]
    private async Task AskAsync()
    {
        ChoosingAsked = false;
        if (Current is not { } tile) return;
        await GuardAsync(async () =>
        {
            if (await MeantAsync(emptyTakesFirst: true) is not { } who) return;
            (_askedEverywhere, _askedGroup, AskNote, Asked) = (false, tile.Group, null, who);
            NameText = "";
            // Start at a face that still needs the answer.
            if (!AskOpen(tile)) AskStep();
        });
    }

    [RelayCommand]
    private void StopAsking()
    {
        var looking = _askedEverywhere;
        (Asked, AskNote, ChoosingAsked, _askedEverywhere) = (null, null, false, false);
        // The list of look-alikes is only there for the question: with it over, the usual list comes back.
        if (looking && IsLooking) LikePerson = Likes.FirstOrDefault();
    }

    /// <summary>Still needs an answer to "is this they?": of the group asked about, a face with no name and no "not they".</summary>
    private bool AskOpen(FaceTileViewModel tile) => Asked is { } who && (_askedEverywhere || tile.Group == _askedGroup) && tile.Person is null && !tile.IsDimmed && !tile.IsNot(who);

    /// <summary>On to the next face of the group that still needs the answer; after the last, back to the ones left for later.</summary>
    private void AskStep(bool answered = true)
    {
        if (answered)
        {
            ShowBoxes();
            Count();
        }
        if (Current is not { } tile) return;
        var at = At(tile);
        var next = _shown.Skip(at + 1).FirstOrDefault(AskOpen) ?? _shown.Take(Math.Max(at, 0)).FirstOrDefault(AskOpen);
        AskNote = next is null && !AskOpen(tile)
            ? (_askedEverywhere ? "Every face in this list has its answer. F5 looks again, with what you have named since."
                : _askedGroup is null ? "Every face here has its answer." : "Every face of this group has its answer. PgDn: the next group.") : null;
        if (next is not null) Current = next;
    }

    /// <summary>"It is not they": a fact that this face is not that person. A name it had of that person is taken back.</summary>
    private async Task NotTheyAsync(FaceTileViewModel tile, PersonDto who)
    {
        if (tile.Person is { } named && named.Person?.Id == who.Id)
        {
            await client.WithdrawFactAsync(named.Id);
            tile.Person = null;
        }
        if (tile.IsNot(who)) return;
        var not = await AddAsync(tile, FactKind.Person, FactAnswer.No, who.Id, null);
        tile.NotPersons = [.. tile.NotPersons, who];
        _done.Add(new Done([new Change(tile, null, not.Id, who)], false));
    }

    /// <summary>Shift+Y while a name is asked about: every face of the group still without an answer is they.</summary>
    [RelayCommand]
    private async Task AllTheRestAsync()
    {
        if (Current is not { } tile || Asked is not { } who || tile.Group is null) return;
        await GuardAsync(() => NameGroupAsAsync(tile, who));
    }

    /// <summary>"Not a face", whatever is asked about.</summary>
    [RelayCommand]
    private Task NotFaceAsync() => JudgeAsync(FactAnswer.No);

    /// <summary>Asks who the current face looks like. The answer is dropped when another face is current by then.</summary>
    private async Task AskWhoAsync(FaceTileViewModel? tile)
    {
        _looksLike = [];
        Suggest();
        if (tile?.FindingId is not { } finding || tile.IsDimmed) return;
        try
        {
            // Stepping fast through the faces must not ask for each one passed: only for the one stayed on.
            await Task.Delay(Settle);
            if (!ReferenceEquals(Current, tile)) return;
            var who = await client.WhoAsync(finding);
            if (!ReferenceEquals(Current, tile)) return;
            _looksLike = who;
            // The answer comes while the box may be in use: what is typed and picked stays.
            Suggest(_pick);
        }
        catch (MosaicApiException)
        {
            // Only a hint: without it the names are simply offered as before.
        }
    }

    /// <summary>A number key: the name with that number, for this face or (with Shift) for its whole group.</summary>
    [RelayCommand]
    private async Task TakeAsync(string key)
    {
        var group = key.StartsWith('g');
        if (!int.TryParse(key.TrimStart('g'), CultureInfo.InvariantCulture, out var number) || number < 1 || number > Suggestions.Count) return;
        var who = Suggestions[number - 1].Person;
        if (Current is not { } tile) return;
        if (group && tile.Group is not null) await GuardAsync(() => NameGroupAsAsync(tile, who));
        else await GuardAsync(() => GiveNameAsync(tile, who));
    }

    partial void OnSelectedRunChanged(RunRow? value) => PickChanged();

    partial void OnOtherChanged(RunRow? value)
    {
        if (_picking) return;
        // Differences are judged photo by photo: the boxes of one photo belong together.
        if (IsPair)
        {
            _picking = true;
            OrderIndex = 1;
            _picking = false;
        }
        PickChanged();
    }

    private void PickChanged()
    {
        if (!_picking) _ = RefreshAsync();
    }

    partial void OnShowIndexChanged(int value) => Filter();

    partial void OnOnlyDifferencesChanged(bool value) => Filter();

    partial void OnOrderIndexChanged(int value)
    {
        if (_picking) return;
        Sort();
        Show(keep: Current);
    }

    private void Filter()
    {
        if (!_picking) Show(keep: Current);
    }

    partial void OnShowOthersChanged(bool value) => ShowBoxes();

    partial void OnCurrentChanged(FaceTileViewModel? oldValue, FaceTileViewModel? newValue)
    {
        if (oldValue is not null) oldValue.IsCurrent = false;
        if (newValue is not null) newValue.IsCurrent = true;
        if (newValue is null) CurrentPicture = null;
        else if (oldValue?.Asset.Id != newValue.Asset.Id)
            CurrentPicture = pictures.GetAsync(newValue.Asset, ImageSize.View, problem => Error = problem);
        if (oldValue?.Asset.Id != newValue?.Asset.Id) _ = ShowPresentAsync(newValue);
        ShowBoxes();
        OnPropertyChanged(nameof(CurrentRow));
        // A name is asked about for one group: on a face of another group the question is over.
        if (Asked is not null && !_askedEverywhere && newValue is not null && newValue.Group != _askedGroup) StopAsking();
        ShowProgress();
        _ = AskWhoAsync(newValue);
    }

    private bool BigEnough(FaceTileViewModel tile) => Sizes.Shows(tile.Region.Box!);

    private void ShowBoxes()
    {
        if (Current is not { } current)
        {
            (_onPhoto, CurrentBoxes) = ([], []);
            return;
        }
        // The others are drawn thin. In a crowd the ones too small for the list are left out, unless judged.
        _onPhoto = [.. OfPhoto(current.Asset.Id).Where(tile => ReferenceEquals(tile, current)
            || (ShowOthers && (BigEnough(tile) || !tile.IsGuess)))];
        CurrentBoxes = [.. _onPhoto.Select(tile =>
        {
            // A face a person drew over a tool's box is shown as the person drew it.
            var box = tile.IsFace && tile.Judgement?.Region?.Box is { Count: 4 } drawn ? drawn : tile.Region.Box!;
            return new BoxMark(box[0], box[1], box[2], box[3], tile.Caption, Verified: !tile.IsGuess, Rejected: tile.IsNotFace,
                Current: ReferenceEquals(tile, current), Ignored: tile.IsIgnored,
                Side: tile.Side == ComparedSide.First ? BoxSide.OnlyFirst : tile.Side == ComparedSide.Second ? BoxSide.OnlySecond : BoxSide.Both);
        })];
    }

    // No asking again while this place is open: the list must not move under the hands. F5 asks again.
    public void Enter()
    {
        Sizes.PropertyChanged -= OnSizesChanged;
        Sizes.PropertyChanged += OnSizesChanged;
        _ = RefreshAsync();
    }

    public void Leave() => Sizes.PropertyChanged -= OnSizesChanged;

    private void OnSizesChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => Filter();

    /// <summary>Asked from the Compare place: go through what these two runs disagree on, starting at this photo.</summary>
    public void OpenPair(long first, long second, long? assetId) => _asked = (first, second, assetId);

    /// <summary>Back to one run: its faces, not the differences with another.</summary>
    [RelayCommand]
    private void OneRun() => Other = null;

    /// <summary>A load is under way: the faces shown may be replaced when it ends.</summary>
    public bool IsLoading => _refreshing;

    [RelayCommand]
    public async Task RefreshAsync()
    {
        // One load at a time; a pick made meanwhile is loaded right after.
        if (_refreshing)
        {
            _again = true;
            return;
        }
        _refreshing = true;
        try
        {
            do
            {
                _again = false;
                await LoadAsync();
            } while (_again);
        }
        finally
        {
            _refreshing = false;
        }
    }

    private async Task LoadAsync()
    {
        try
        {
            // A grouping is a run too, but it has no faces of its own to judge.
            var runs = (await client.RunsAsync()).Where(run => run.Tool != BuiltInTool.GroupFaces).ToList();
            var asked = _asked;
            _asked = null;
            var changed = !runs.Select(r => r.Id).SequenceEqual(Runs.Select(r => r.Run.Id));
            if (asked is not null || changed)
            {
                var (selected, other) = asked is { } pair ? (pair.Run, pair.Other) : (SelectedRun?.Run.Id, Other?.Run.Id);
                _picking = true;
                try
                {
                    if (changed)
                    {
                        Runs.Clear();
                        foreach (var run in runs) Runs.Add(new RunRow(run));
                    }
                    SelectedRun = Runs.FirstOrDefault(row => row.Run.Id == selected) ?? Runs.FirstOrDefault();
                    Other = Runs.FirstOrDefault(row => row.Run.Id == other);
                    if (asked is not null) (OrderIndex, ShowIndex, OnlyDifferences) = (1, 0, true);
                }
                finally
                {
                    _picking = false;
                }
            }
            _persons = await client.PersonsAsync();
            Suggest();
            if (SelectedRun is not { } row)
            {
                _all = [];
                Show();
                Summary = "There is no run yet. Start one in the Runs place.";
                return;
            }

            var second = IsPair ? Other : null;
            // The groupings of the run; what was picked stays picked, a new one becomes the one shown.
            var groupings = second is null ? await client.GroupingsAsync(row.Run.Id) : [];
            if (!groupings.Select(g => g.Run.Id).SequenceEqual(Groupings.Select(g => g.Grouping.Run.Id))
                || !groupings.SequenceEqual(Groupings.Select(g => g.Grouping)))
            {
                var (shown, other) = (_wantedGrouping ?? SelectedGrouping?.Grouping.Run.Id, OtherGrouping?.Grouping.Run.Id);
                _wantedGrouping = null;
                _picking = true;
                try
                {
                    Groupings.Clear();
                    foreach (var grouping in groupings) Groupings.Add(new GroupingChoice(grouping));
                    SelectedGrouping = Groupings.FirstOrDefault(g => g.Grouping.Run.Id == shown) ?? Groupings.FirstOrDefault();
                    OtherGrouping = Groupings.FirstOrDefault(g => g.Grouping.Run.Id == other);
                }
                finally
                {
                    _picking = false;
                }
                OnPropertyChanged(nameof(HasGroupings));
                OnPropertyChanged(nameof(IsGroupPair));
            }
            GroupNote = SelectedGrouping is null ? null
                : SelectedGrouping.Line + (IsGroupPair ? "\nagainst " + OtherGrouping!.Line : "");
            var review = second is null
                ? await client.ReviewAsync(row.Run.Id, SelectedGrouping?.Grouping.Run.Id, IsGroupPair ? OtherGrouping!.Grouping.Run.Id : null)
                : await client.ReviewPairAsync(row.Run.Id, second.Run.Id);
            _done.Clear();
            _all = [.. review.Items.Where(item => item.Region.Box is { Count: 4 })
                .Select(item => new FaceTileViewModel(item, pictures, tile => Current = tile))];
            ListPeople();
            if (IsLooking) await LookAsync();
            Sort();
            Show();
            if (asked?.Asset is { } assetId && _shown.FirstOrDefault(tile => tile.Asset.Id == assetId) is { } there) Current = there;
            Error = null;
            _ = CountOpenAsync();
        }
        catch (MosaicApiException e)
        {
            Error = e.Message;
        }
    }

    private void Sort()
    {
        if (IsLooking)
        {
            // The likeliest first; what does not look like the person is not in the list anyway.
            _all = [.. _all.OrderBy(tile => tile.Likeness ?? double.MaxValue).ThenBy(tile => tile.Asset.Id).ThenBy(tile => tile.FindingId)];
            return;
        }
        if (OrderIndex == 0)
        {
            // The least certain first: that is where a tool is most often wrong. What was drawn by hand comes last.
            _all = [.. _all.OrderBy(tile => tile.Score ?? double.MaxValue).ThenBy(tile => tile.Asset.Id).ThenBy(tile => tile.FindingId)];
            return;
        }
        if (OrderIndex == 2)
        {
            // Group by group, the largest first; in a group the largest faces first: they are the easiest to tell.
            // What is in no group follows, the largest first too.
            _all = [.. _all.OrderBy(tile => tile.Group ?? int.MaxValue).ThenByDescending(tile => tile.Size)
                .ThenBy(tile => tile.Asset.Id).ThenBy(tile => tile.FindingId)];
            return;
        }
        if (OrderIndex == 4)
        {
            // Group by group, and in a group folder by folder: the faces of one occasion side by side, which
            // makes a person easier to recognise.
            _all = [.. _all.OrderBy(tile => tile.Group ?? int.MaxValue).ThenBy(tile => tile.Folder, StringComparer.OrdinalIgnoreCase)
                .ThenBy(tile => tile.Asset.FileName, StringComparer.OrdinalIgnoreCase).ThenBy(tile => tile.Region.Box![0])];
            return;
        }
        if (OrderIndex == 3)
        {
            // The easiest first: a large face is told at a glance, a tiny one is the hardest.
            _all = [.. _all.OrderByDescending(tile => tile.Size).ThenBy(tile => tile.Asset.Id).ThenBy(tile => tile.FindingId)];
            return;
        }
        // Photo by photo: the photos with the most still to decide first; in a photo the differences first, then left to right.
        var open = _all.GroupBy(tile => tile.Asset.Id).ToDictionary(photo => photo.Key,
            photo => photo.Count(tile => tile.IsGuess && (tile.Side is null || tile.IsOneSided)));
        _all = [.. _all.OrderByDescending(tile => open[tile.Asset.Id]).ThenBy(tile => tile.Asset.Id)
            .ThenBy(tile => tile.IsOneSided ? 0 : 1).ThenBy(tile => tile.Region.Box![0]).ThenBy(tile => tile.Region.Box![1])];
    }

    public void SetGridWidth(double width)
    {
        var columns = Math.Max(1, (int)(width / TileSize));
        if (columns == _columns) return;
        _columns = columns;
        Rows = [.. _shown.Chunk(_columns).Select(chunk => new FaceRow(chunk))];
        OnPropertyChanged(nameof(CurrentRow));
    }

    /// <summary>What the list is about: with two runs, by default only what they disagree on; never what is too small.</summary>
    private bool InScope(FaceTileViewModel tile) =>
        BigEnough(tile) && (!IsPair || !OnlyDifferences || tile.Side != ComparedSide.Both);

    private bool Wanted(FaceTileViewModel tile) => LikePerson?.Person is { } like ? tile.Likeness is not null && OpenFor(tile, like)
        : SelectedPerson?.Person is { } who ? tile.Person?.Person?.Id == who.Id
        : (!OnlyGroupDiffers || !IsGroupPair || tile.GroupDiffers)
        && ShowIndex switch { 0 => tile.IsGuess, 1 => !tile.IsGuess, 3 => tile.Person is null && !tile.IsDimmed, _ => true };

    /// <summary>Lays the grid out again. Only called on purpose (load, filter): judging never moves the tiles.</summary>
    private void Show(FaceTileViewModel? keep = null)
    {
        _scope = [.. _all.Where(InScope)];
        _shown = [.. _all.Where(tile => (InScope(tile) && Wanted(tile)) || ReferenceEquals(tile, keep))];
        Index();
        Lay();
        Current = keep is not null && _place.ContainsKey(keep) ? keep : _shown.FirstOrDefault();
        ShowBoxes();
        Count();
    }

    private void Count()
    {
        int faces = 0, notFaces = 0, ignored = 0, named = 0, drawn = 0;
        foreach (var tile in _scope)
        {
            if (tile.IsFace) faces++;
            else if (tile.IsNotFace) notFaces++;
            else if (tile.IsIgnored) ignored++;
            if (tile.Person is not null) named++;
            if (tile.FindingId is null) drawn++;
        }
        var what = IsPair && OnlyDifferences ? "differences" : "faces";
        Summary = _all.Count == 0
            ? (SelectedRun is null ? "Pick a run." : IsPair ? "These two runs have found no face (yet)." : "This run has found no face (yet).")
            : string.Create(CultureInfo.InvariantCulture,
                $"{faces + notFaces + ignored} of {_scope.Count} {what} judged: {faces} faces, {notFaces} not faces, {ignored} ignored.   {named} named.   {drawn} drawn by hand.")
              + (_scope.Count < _all.Count ? string.Create(CultureInfo.InvariantCulture, $"   {_all.Count - _scope.Count} left out.") : "");
        OnPropertyChanged(nameof(CurrentTitle));
        ShowProgress();
    }

    // ---- how far the group is ----

    /// <summary>Of the current face's group (or, looking for one person, of the list): how many faces, and how many have an answer.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasProgress))]
    public partial int ProgressTotal { get; set; }

    [ObservableProperty]
    public partial int ProgressDone { get; set; }

    [ObservableProperty]
    public partial string ProgressText { get; set; } = "";

    /// <summary>Nothing of the group is left to answer.</summary>
    [ObservableProperty]
    public partial bool ProgressComplete { get; set; }

    public bool HasProgress => ProgressTotal > 0;

    /// <summary>A face has its answer when it is named, said not to be somebody, taken out, not a face or ignored.</summary>
    private static bool Answered(FaceTileViewModel tile) => tile.Person is not null || tile.IsDimmed || tile.NotPersons.Count > 0 || tile.TakenOut;

    private void ShowProgress()
    {
        if (Current is not { } tile || (!IsLooking && tile.Group is null))
        {
            (ProgressTotal, ProgressDone, ProgressText, ProgressComplete) = (0, 0, "", false);
            return;
        }
        var faces = IsLooking ? _shown : _groupScope.GetValueOrDefault(tile.Group!.Value) ?? [];
        var (done, named) = (faces.Count(Answered), faces.Count(other => other.Person is not null));
        if (IsLooking) LikePerson!.Open = faces.Count - done;   // the number in the picker follows the answers
        (ProgressTotal, ProgressDone, ProgressComplete) = (faces.Count, done, faces.Count > 0 && done == faces.Count);
        var what = IsLooking ? $"Looks like {LikePerson!.Person!.Name}" : string.Create(CultureInfo.InvariantCulture, $"Group {tile.Group + 1}");
        ProgressText = string.Create(CultureInfo.InvariantCulture, $"{what}: {done} of {faces.Count} answered, {named} named")
            + (ProgressComplete ? (IsLooking ? ".   ✔ Done." : ".   ✔ Done: PgDn goes to the next group.") : string.Create(CultureInfo.InvariantCulture, $", {faces.Count - done} to go."));
    }

    // ---- the keys ----

    /// <summary>"Yes, a face." Then on to the next.</summary>
    [RelayCommand]
    private Task ConfirmAsync() => Asked is { } who ? AnswerAskedAsync(who, they: true) : JudgeAsync(FactAnswer.Yes);

    /// <summary>"No, not a face." Then on to the next.</summary>
    [RelayCommand]
    private Task RejectAsync() => Asked is { } who ? AnswerAskedAsync(who, they: false) : JudgeAsync(FactAnswer.No);

    /// <summary>While a name is asked about: "it is they" (a face, with that name) or "it is not they".</summary>
    private async Task AnswerAskedAsync(PersonDto who, bool they)
    {
        if (Current is not { } tile) return;
        await GuardAsync(async () =>
        {
            if (they) await GiveNameAsync(tile, who, step: false);
            else await NotTheyAsync(tile, who);
            AskStep();
        });
    }

    /// <summary>"Leave this out": too small, too blurred, one of a crowd. Counts for nothing and is not asked again.</summary>
    [RelayCommand]
    private Task IgnoreAsync() => JudgeAsync(FactAnswer.Ignore);

    /// <summary>"None of the rest in this photo is a face": every guess of this photo that is in the list.</summary>
    [RelayCommand]
    private Task RejectRestAsync() => JudgeRestAsync(FactAnswer.No);

    /// <summary>"Leave the rest of this photo out": for a crowd, after the faces that matter are judged.</summary>
    [RelayCommand]
    private Task IgnoreRestAsync() => JudgeRestAsync(FactAnswer.Ignore);

    private async Task<Change?> AnswerAsync(FaceTileViewModel tile, string answer)
    {
        long? judgement = null;
        if (tile.Judgement?.Answer != answer)
        {
            tile.Judgement = await AddAsync(tile, FactKind.Face, answer, null, tile.Judgement?.Id);
            judgement = tile.Judgement.Id;
        }
        // Only a face is somebody: a name given before is taken back.
        if (answer != FactAnswer.Yes && tile.Person is { } named)
        {
            await client.WithdrawFactAsync(named.Id);
            tile.Person = null;
        }
        return judgement is null ? null : new Change(tile, judgement, null);
    }

    private async Task JudgeAsync(string answer)
    {
        if (Current is not { } tile) return;
        await GuardAsync(async () =>
        {
            if (await AnswerAsync(tile, answer) is { } change) _done.Add(new Done([change], false));
            if (IsAsking) AskStep();
            else Step(1);
        });
    }

    private async Task JudgeRestAsync(string answer)
    {
        if (Current is not { } tile) return;
        await GuardAsync(async () =>
        {
            var changes = new List<Change>();
            try
            {
                foreach (var rest in OfPhoto(tile.Asset.Id).Where(other => _place.ContainsKey(other) && other.IsGuess).ToList())
                    if (await AnswerAsync(rest, answer) is { } change) changes.Add(change);
            }
            finally
            {
                if (changes.Count > 0) _done.Add(new Done(changes, false));
            }
            // On to the next thing still to judge, which is in another photo now.
            var next = _shown.Skip(At(tile) + 1).FirstOrDefault(other => other.IsGuess);
            ShowBoxes();
            Count();
            if (next is not null) Current = next;
        });
    }

    /// <summary>"This is …": the name picked below, or a new person with the typed name. Says "a face" too.</summary>
    [RelayCommand]
    private async Task NameAsync()
    {
        if (Current is not { } tile) return;
        await GuardAsync(async () =>
        {
            if (await MeantAsync(emptyTakesFirst: false) is { } who) await GiveNameAsync(tile, who);
        });
    }

    /// <summary>
    /// "All of these are …": the name goes to every face of the current one's group that is in the list and
    /// has no answer against it (not rejected, not ignored, not named already, not said to be somebody else).
    /// One fact per face, one undo. Faces that do not belong are taken out first: X, N, I, or their own name.
    /// </summary>
    [RelayCommand]
    private async Task NameGroupAsync()
    {
        if (Current is not { } tile) return;
        if (tile.Group is null)
        {
            await NameAsync();
            return;
        }
        await GuardAsync(async () =>
        {
            if (await MeantAsync(emptyTakesFirst: false) is { } who) await NameGroupAsAsync(tile, who);
        });
    }

    private async Task NameGroupAsAsync(FaceTileViewModel tile, PersonDto who)
    {
        var changes = new List<Change>();
        try
        {
            foreach (var member in _shown.Where(other => other.Group == tile.Group && !other.IsDimmed && other.Person is null && !other.IsNot(who)).ToList())
            {
                if (member.TakenOut)
                {
                    // Taken out of the group: it is not this person. That is worth knowing too.
                    var not = await AddAsync(member, FactKind.Person, FactAnswer.No, who.Id, null);
                    member.NotPersons = [.. member.NotPersons, who];
                    changes.Add(new Change(member, null, not.Id, who));
                    continue;
                }
                long? judgement = null;
                if (!member.IsFace)
                {
                    member.Judgement = await AddAsync(member, FactKind.Face, FactAnswer.Yes, null, member.Judgement?.Id);
                    judgement = member.Judgement.Id;
                }
                member.Person = await AddAsync(member, FactKind.Person, FactAnswer.Yes, who.Id, null);
                changes.Add(new Change(member, judgement, member.Person.Id));
            }
        }
        finally
        {
            if (changes.Count > 0) _done.Add(new Done(changes, false));
        }
        NameText = "";
        ShowBoxes();
        Count();
        if (IsAsking) AskStep();
        else MoveGroup(1);
    }

    /// <summary>Groups the faces of the run by how alike they are, and shows them group by group.</summary>
    [RelayCommand]
    private async Task GroupAsync()
    {
        if (SelectedRun is not { } row) return;
        await GuardAsync(async () =>
        {
            GroupNote = "Grouping…";
            // Faces the slider hides are left out of the grouping too: small faces group badly.
            var made = await client.GroupAsync(row.Run.Id, new GroupRequest(
                Method: GroupMethodIndex == 1 ? GroupMethod.Whispers : GroupMethod.Density, MinSize: Sizes.MinPercent / 100));
            // The one shown until now is kept beside the new one, so the two can be held against each other.
            var before = SelectedGrouping;
            _wantedGrouping = made.Run.Id;
            _picking = true;
            (Other, OrderIndex) = (null, 2);
            _picking = false;
            await RefreshAsync();
            if (before is not null && Groupings.FirstOrDefault(g => g.Grouping.Run.Id == before.Grouping.Run.Id) is { } old
                && old.Grouping.Run.Id != made.Run.Id)
                OtherGrouping = old;
        });
    }

    /// <summary>
    /// "This face does not belong to its group." With the group not named yet: it is marked, the group's
    /// name will pass it by and a fact will say it is not that person. With the group named already: its
    /// name is taken back and the fact "not that person" is written at once. X again undoes the mark.
    /// </summary>
    [RelayCommand]
    private async Task TakeOutAsync()
    {
        if (Current is not { } tile || (tile.Group is null && tile.Person is null)) return;
        await GuardAsync(async () =>
        {
            if (tile.Person is { Person: { } who } named)
            {
                await client.WithdrawFactAsync(named.Id);
                tile.Person = null;
                var not = await AddAsync(tile, FactKind.Person, FactAnswer.No, who.Id, null);
                tile.TakenOut = true;
                if (!tile.IsNot(who)) tile.NotPersons = [.. tile.NotPersons, who];
                _done.Add(new Done([new Change(tile, null, not.Id, who)], false));
            }
            else tile.TakenOut = !tile.TakenOut;
            ShowBoxes();
            Step(1);
        });
    }

    /// <summary>To the first face of the next (or the previous) group in the list.</summary>
    [RelayCommand]
    private void StepGroup(string direction) => MoveGroup(direction == "previous" ? -1 : 1);

    private void MoveGroup(int by)
    {
        if (Current is not { } tile) return;
        var at = At(tile);
        if (by > 0)
        {
            var next = _shown.Skip(at + 1).FirstOrDefault(other => other.Group != tile.Group);
            if (next is not null) Current = next;
            return;
        }
        // Back: to the start of this group, or from there to the start of the one before.
        var start = at;
        while (start > 0 && _shown[start - 1].Group == tile.Group) start--;
        if (start == at && at > 0)
        {
            start = at - 1;
            while (start > 0 && _shown[start - 1].Group == _shown[at - 1].Group) start--;
        }
        Current = _shown[start];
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

    private async Task GiveNameAsync(FaceTileViewModel tile, PersonDto who, bool step = true)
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
        if (judgement is not null || person is not null) _done.Add(new Done([new Change(tile, judgement, person)], false));
        NameText = "";
        if (step) Step(1);
    }

    private Task<FactDto> AddAsync(FaceTileViewModel tile, string kind, string answer, long? personId, long? replaces) =>
        client.AddFactAsync(new CreateFactRequest(tile.Asset.Id, kind, answer,
            tile.FindingId is null ? tile.Region : null, personId, replaces, tile.FindingId));

    /// <summary>Takes back what the last key press added, all of it. The places are then unjudged again.</summary>
    [RelayCommand]
    private async Task UndoAsync()
    {
        if (_done.Count == 0) return;
        var last = _done[^1];
        await GuardAsync(async () =>
        {
            foreach (var change in last.Changes)
            {
                if (change.PersonFact is { } person)
                {
                    await client.WithdrawFactAsync(person);
                    if (change.Not is { } not) change.Tile.NotPersons = [.. change.Tile.NotPersons.Where(p => p.Id != not.Id)];
                    else change.Tile.Person = null;
                }
                if (change.JudgementFact is { } judgement)
                {
                    await client.WithdrawFactAsync(judgement);
                    change.Tile.Judgement = null;
                }
            }
            _done.RemoveAt(_done.Count - 1);
            var first = last.Changes[0].Tile;
            if (last.Added)
            {
                // A face drawn by hand that is taken back is no longer there at all.
                // The other tiles stay where they are; the face before it becomes the current one.
                var at = At(first);
                _all.Remove(first);
                _scope.Remove(first);
                _shown = [.. _shown.Where(tile => !ReferenceEquals(tile, first))];
                Index();
                Lay();
                if (ReferenceEquals(Current, first) || Current is null)
                    Current = _shown.Count == 0 ? null : _shown[Math.Clamp(at - 1, 0, _shown.Count - 1)];
            }
            else if (_place.ContainsKey(first)) Current = first;
            ShowBoxes();
            Count();
        });
    }

    /// <summary>
    /// A box drawn on the photo by hand: "a face, exactly here". Drawn over a guess (the tool's box was not
    /// good), it is the answer to that guess and the drawn box is what is kept as the truth. Drawn where
    /// no tool has anything, it is a face the tools missed.
    /// </summary>
    [RelayCommand]
    private async Task DrawnAsync(BoxMark box)
    {
        if (Current is not { } beside) return;
        await GuardAsync(async () =>
        {
            var region = new RegionDto([Math.Round(box.X, 5), Math.Round(box.Y, 5), Math.Round(box.Width, 5), Math.Round(box.Height, 5)]);
            var drawn = Box.FromArray(region.Box)!.Value;
            var over = OfPhoto(beside.Asset.Id).Where(tile => tile.IsGuess)
                .Select(tile => (Tile: tile, Overlap: Box.FromArray(tile.Region.Box)!.Value.Overlap(drawn)))
                .Where(pair => pair.Overlap >= BoxMatching.DefaultOverlap).OrderByDescending(pair => pair.Overlap)
                .Select(pair => pair.Tile).FirstOrDefault();
            var fact = await client.AddFactAsync(new CreateFactRequest(beside.Asset.Id, FactKind.Face, FactAnswer.Yes, region));
            if (over is not null)
            {
                over.Judgement = fact;
                _done.Add(new Done([new Change(over, fact.Id, null)], false));
                if (_place.ContainsKey(over)) Current = over;
                ShowBoxes();
                Count();
                return;
            }
            var tile = new FaceTileViewModel(new ReviewItemDto(null, beside.Asset, region, null, fact, null), pictures, picked => Current = picked);
            _done.Add(new Done([new Change(tile, fact.Id, null)], true));
            // It takes its place right after the face it was drawn beside, and is the current one: ready to be named.
            Insert(tile, beside);
            Current = tile;
            Count();
        });
    }

    private void Insert(FaceTileViewModel tile, FaceTileViewModel after)
    {
        if (!_all.Contains(tile)) _all.Insert(_all.IndexOf(after) + 1, tile);
        if (!_scope.Contains(tile)) _scope.Add(tile);
        var at = At(after) + 1;
        _shown = [.. _shown.Take(at), tile, .. _shown.Skip(at)];
        Index();
        Lay();
    }

    /// <summary>A click on a box of the photo: that face becomes the one in question, also when the list left it out.</summary>
    [RelayCommand]
    private void Picked(BoxMark box)
    {
        var at = CurrentBoxes.ToList().FindIndex(mark => ReferenceEquals(mark, box));
        if (at < 0 || at >= _onPhoto.Count || Current is not { } current) return;
        var tile = _onPhoto[at];
        if (ReferenceEquals(tile, current)) return;
        if (!_place.ContainsKey(tile)) Insert(tile, current);
        Current = tile;
    }

    [RelayCommand]
    private void Move(string direction)
    {
        // While a name is asked about, "later" goes to the next face that still needs the answer.
        if (IsAsking && direction == "next") AskStep(answered: false);
        else Step(direction switch { "next" => 1, "previous" => -1, "down" => _columns, "up" => -_columns, _ => 0 }, answered: false);
    }

    /// <param name="answered">Something was said just now: the boxes and the numbers are brought up to date first.
    /// A plain move changes neither.</param>
    private void Step(int by, bool answered = true)
    {
        if (answered)
        {
            ShowBoxes();
            Count();
        }
        if (Current is not { } tile) return;
        var index = At(tile) + by;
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
