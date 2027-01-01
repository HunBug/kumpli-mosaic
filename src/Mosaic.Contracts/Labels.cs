namespace Mosaic.Contracts;

/// <summary>A run that said something of whole photos of a sample (a level). The newest of each tool.</summary>
/// <param name="Boxes">The run also gave boxes with labels (a body detector).</param>
/// <param name="Note">What the run says of itself; for our own model, how it did on photos it had not seen.</param>
public sealed record LabelRunDto(long RunId, string Tool, string ToolVersion, bool Boxes, int Done, int Total, string? Note = null);

/// <summary>What one run said of one photo as a whole.</summary>
/// <param name="Level">none, mild, nude, explicit; or nsfw from a tool that only knows "plain or not".</param>
/// <param name="Score">How sure the tool is that the photo is not plain, 0 … 1.</param>
public sealed record SaidDto(long RunId, string Level, double Score);

/// <summary>One photo of the sample with the level a person gave it (when one did) and what every run said.</summary>
public sealed record LabelItemDto(AssetDto Asset, FactDto? Level, IReadOnlyList<SaidDto> Says);

/// <summary>A sample, to give its photos levels: every photo, with what the tools said of it.</summary>
public sealed record LabelSheetDto(SampleDto Sample, IReadOnlyList<LabelRunDto> Runs, IReadOnlyList<LabelItemDto> Items);

/// <summary>A box with a label that a run gave in one photo.</summary>
public sealed record LabelBoxDto(long FindingId, long RunId, RegionDto Region, double? Score, string Label);

/// <summary>One photo, to judge its boxes: what the runs found and what a person has said of boxes in it.</summary>
/// <param name="Facts">The current "body" facts of the photo: confirmed, rejected, ignored and drawn by hand.</param>
public sealed record LabelBoxesDto(IReadOnlyList<LabelBoxDto> Boxes, IReadOnlyList<FactDto> Facts);

/// <summary>The boxes of one label, or of all, held against what a person said. See <c>Scoring</c>.</summary>
public sealed record LabelCountDto(string Label, int Right, int Wrong, int Missed);

/// <summary>How the labelled boxes of one run stand against what a person said, over the whole sample.</summary>
/// <param name="NotJudged">Boxes nobody has looked at yet: they count neither for nor against the run.</param>
public sealed record LabelBoxScoreDto(long RunId, string Tool, int Right, int Wrong, int Missed, int NotJudged, int Ignored,
    double? Precision, double? Recall, IReadOnlyList<LabelCountDto> ByLabel);

/// <summary>One of the model's three questions ("nude or more?") after training.</summary>
/// <param name="Are">Photos with a level that are this level or more; <paramref name="AreNot"/>: that are less.</param>
/// <param name="Learnt">False: too few photos on one side, the question was left out.</param>
/// <param name="Sorted">How well the model sorts such photos to the front, on photos it had not seen (average precision, 1 is best).</param>
/// <param name="SortedWithHalf">The same with only half of the levels: how much the second half helped.</param>
public sealed record LabelCutDto(string Cut, int Are, int AreNot, bool Learnt, double? Sorted, double? SortedWithHalf);

/// <summary>Our own level model was trained and has said its level of every photo of the sample.</summary>
/// <param name="Photos">Photos with a level and an embedding that it learnt from (of every sample).</param>
public sealed record LabelTrainDto(long RunId, int Photos, IReadOnlyList<LabelCutDto> Cuts, string Note);
