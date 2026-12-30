namespace Mosaic.Contracts;

/// <summary>One place in a picture to judge: something a run found, with what a person has already said about it.</summary>
/// <param name="FindingId">Null for a place a person marked that the run did not find (a missed one).</param>
/// <param name="Region">The finding's box; for a missed one, the box the person drew.</param>
/// <param name="Judgement">The fact that says whether this is one (yes) or not (no). Null: nobody has looked yet.</param>
/// <param name="Person">The fact that says who it is, when someone said so.</param>
/// <param name="Side">Only when two runs are gone through together: both, first or second (see <see cref="ComparedSide"/>).
/// For "both" the finding, box and score are the first run's.</param>
/// <param name="GroupDiffers">When two groupings are held against each other: the other one puts this face differently.</param>
/// <param name="Group">The group the newest grouping of the run put this face in (0 is the largest). Null: in none, or not grouped yet.</param>
/// <param name="NotPersons">The persons a person has said this face is not ("not they"). Null: none.</param>
public sealed record ReviewItemDto(long? FindingId, AssetDto Asset, RegionDto Region, double? Score, FactDto? Judgement, FactDto? Person,
    string? Side = null, int? Group = null, bool GroupDiffers = false, IReadOnlyList<PersonDto>? NotPersons = null);

/// <summary>Everything a run found of one kind, held against the facts, for the Verify place.</summary>
/// <param name="Second">Set when two runs are gone through together: then the items are what either of them found.</param>
/// <param name="GroupRun">The grouping run the groups come from, when the run's faces have been grouped.</param>
/// <param name="Total">How many items there are after the filters asked for, of which <paramref name="Items"/> may be one page.</param>
/// <param name="Counts">The run in numbers, over everything that is large enough: not only the page.</param>
public sealed record RunReviewDto(RunDto Run, string Kind, IReadOnlyList<ReviewItemDto> Items, RunDto? Second = null, long? GroupRun = null,
    int Total = 0, ReviewCountsDto? Counts = null);

/// <summary>What is judged and named in a run, counted by the server so a list can be shown in pages.</summary>
/// <param name="InScope">Places large enough to be listed (see the smallest size asked for).</param>
/// <param name="LeftOut">Places smaller than that.</param>
public sealed record ReviewCountsDto(int InScope, int Faces, int NotFaces, int Ignored, int Named, int Drawn, int LeftOut);

/// <summary>What a review can be asked to show, and in which order.</summary>
public static class ReviewShow
{
    public const string ToDo = "todo";
    public const string Judged = "judged";
    public const string All = "all";
    /// <summary>Faces, or guesses nobody rejected, that have no name.</summary>
    public const string Unnamed = "unnamed";
}

public static class ReviewOrder
{
    /// <summary>The least certain first.</summary>
    public const string Certain = "certain";
    public const string Photo = "photo";
    /// <summary>Group by group, in a group the largest first.</summary>
    public const string Group = "group";
    public const string Largest = "largest";
    /// <summary>Group by group, in a group folder by folder.</summary>
    public const string Folder = "folder";
}

/// <summary>What became of one box when a run was held against the facts.</summary>
public static class ScoredAs
{
    /// <summary>The run found it and a person confirmed it.</summary>
    public const string Right = "right";
    /// <summary>The run found it and a person said there is no such thing there.</summary>
    public const string Wrong = "wrong";
    /// <summary>A person confirmed it and the run has nothing there.</summary>
    public const string Missed = "missed";
    /// <summary>The run found it and nobody has looked yet. Counts neither for nor against the run.</summary>
    public const string NotJudged = "not judged";
    /// <summary>The run found it and a person said "ignore". Counts neither for nor against the run.</summary>
    public const string Ignored = "ignored";
}

public sealed record ScoredBoxDto(string As, RegionDto Region, double? Score);

public sealed record ScoredAssetDto(AssetDto Asset, int Right, int Wrong, int Missed, int NotJudged, IReadOnlyList<ScoredBoxDto> Boxes, int Ignored = 0);

/// <summary>A run in numbers, from the facts: the same rule for every tool, so runs can be compared.</summary>
/// <param name="JudgedAssets">Files of the run with at least one fact of this kind. Only they are listed in <paramref name="Assets"/>.</param>
/// <param name="NotJudged">Findings nobody has looked at, over all files of the run.</param>
/// <param name="Precision">Of what the run found and a person judged, how much was right. Null when nothing was judged.</param>
/// <param name="Recall">Of what a person confirmed, how much the run found. Null when nothing is confirmed.</param>
public sealed record RunScoreDto(
    RunDto Run, string Kind, double MinOverlap, int JudgedAssets, int Right, int Wrong, int Missed, int NotJudged,
    double? Precision, double? Recall, IReadOnlyList<ScoredAssetDto> Assets, int Ignored = 0);
