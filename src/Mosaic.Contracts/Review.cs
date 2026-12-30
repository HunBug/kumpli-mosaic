namespace Mosaic.Contracts;

/// <summary>One place in a picture to judge: something a run found, with what a person has already said about it.</summary>
/// <param name="FindingId">Null for a place a person marked that the run did not find (a missed one).</param>
/// <param name="Region">The finding's box; for a missed one, the box the person drew.</param>
/// <param name="Judgement">The fact that says whether this is one (yes) or not (no). Null: nobody has looked yet.</param>
/// <param name="Person">The fact that says who it is, when someone said so.</param>
public sealed record ReviewItemDto(long? FindingId, AssetDto Asset, RegionDto Region, double? Score, FactDto? Judgement, FactDto? Person);

/// <summary>Everything a run found of one kind, held against the facts, for the Verify place.</summary>
public sealed record RunReviewDto(RunDto Run, string Kind, IReadOnlyList<ReviewItemDto> Items);
