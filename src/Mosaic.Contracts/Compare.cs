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
public sealed record ComparedBoxDto(
    string Side, RegionDto Region, double? ScoreFirst = null, double? ScoreSecond = null, double? Overlap = null, RegionDto? RegionSecond = null);

public sealed record ComparedAssetDto(AssetDto Asset, int Both, int OnlyFirst, int OnlySecond, IReadOnlyList<ComparedBoxDto> Boxes);

/// <summary>Two runs held against each other, on the files both have finished. No facts are involved: this
/// says where the tools disagree, not which one is right.</summary>
/// <param name="AverageOverlap">Over the boxes both found. Null when there is none.</param>
public sealed record RunComparisonDto(
    RunDto First, RunDto Second, string Kind, double MinOverlap, int Compared, int Differing,
    int Both, int OnlyFirst, int OnlySecond, double? AverageOverlap, IReadOnlyList<ComparedAssetDto> Assets);
