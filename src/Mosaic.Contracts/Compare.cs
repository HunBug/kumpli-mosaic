namespace Mosaic.Contracts;

/// <summary>Which of two compared runs has a box.</summary>
public static class ComparedSide
{
    public const string Both = "both";
    public const string First = "first";
    public const string Second = "second";
}

/// <summary>One box of a comparison of two runs.</summary>
/// <param name="Side">both, first or second: who found it.</param>
/// <param name="Region">The box. For "both": as the first run drew it.</param>
/// <param name="RegionSecond">For "both": the same thing as the second run drew it.</param>
/// <param name="Overlap">For "both": how much the two boxes cover each other, 0 to 1.</param>
/// <param name="Answer">What a person said about this place: yes, no or ignore. Null: nobody has looked yet.</param>
public sealed record ComparedBoxDto(
    string Side, RegionDto Region, double? ScoreFirst = null, double? ScoreSecond = null, double? Overlap = null, RegionDto? RegionSecond = null,
    string? Answer = null);

/// <param name="Open">Boxes only one of the two has that nobody has judged yet: the differences still to decide.</param>
public sealed record ComparedAssetDto(AssetDto Asset, int Both, int OnlyFirst, int OnlySecond, IReadOnlyList<ComparedBoxDto> Boxes, int Open = 0);

/// <summary>Two runs held against each other, on the files both have finished. Where they disagree needs no
/// facts; each box also says what a person has already decided about it, so the open differences can be told
/// from the settled ones.</summary>
/// <param name="AverageOverlap">Over the boxes both found. Null when there is none.</param>
public sealed record RunComparisonDto(
    RunDto First, RunDto Second, string Kind, double MinOverlap, int Compared, int Differing,
    int Both, int OnlyFirst, int OnlySecond, double? AverageOverlap, IReadOnlyList<ComparedAssetDto> Assets);
