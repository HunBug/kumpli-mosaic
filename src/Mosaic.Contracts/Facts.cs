using System.Text.Json;

namespace Mosaic.Contracts;

public sealed record PersonDto(long Id, Guid Uid, string Name, string Kind);

public sealed record CreatePersonRequest(string Name, string Kind = "person");

public sealed record RenamePersonRequest(string Name);

/// <summary>What a person states. Give <c>FromFinding</c> to confirm or reject what a tool found.</summary>
/// <param name="Value">What is said in words, for the kinds that say something (a level, a label).</param>
/// <param name="Replaces">The fact this one corrects, when it corrects one.</param>
public sealed record CreateFactRequest(
    long AssetId, string Kind, string Answer, RegionDto? Region = null, long? PersonId = null,
    long? Replaces = null, long? FromFinding = null, string? By = null, string? Value = null);

public sealed record FactDto(
    long Id, Guid Uid, long AssetId, RegionDto? Region, string Kind, string Answer, PersonDto? Person,
    long? Replaces, JsonElement Source, string CreatedBy, DateTime CreatedAt, bool IsCurrent, string? Value = null);

public sealed record FactRestoreDto(int FilesRead, int LinesRead, int FactsAdded, int AlreadyThere, int PersonsAdded, int AssetsAddedAsUnknown);

/// <summary>"This face looks like …": a person whose named faces are near it.</summary>
/// <param name="Distance">Cosine distance to the nearest named face of that person: 0 the same, 1 unrelated.</param>
/// <param name="Faces">How many named faces of the person there were to compare with.</param>
/// <param name="Near">Near enough to be offered as a guess. False: only listed, to sort the names by likeness.</param>
public sealed record WhoDto(PersonDto Person, double Distance, int Faces, bool Near = true);

/// <summary>"This face of the run looks like the person asked about."</summary>
/// <param name="Distance">Cosine distance to the nearest named face of that person: 0 the same, 1 unrelated.</param>
public sealed record LooksLikeDto(long FindingId, double Distance);

/// <summary>How many faces of a run look like a person and still wait for an answer.</summary>
public sealed record OpenCountDto(PersonDto Person, int Open);
