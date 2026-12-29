using System.Text.Json;

namespace Mosaic.Contracts;

public sealed record PersonDto(long Id, Guid Uid, string Name, string Kind);

public sealed record CreatePersonRequest(string Name, string Kind = "person");

public sealed record RenamePersonRequest(string Name);

/// <summary>What a person states. Give <c>FromFinding</c> to confirm or reject what a tool found.</summary>
/// <param name="Replaces">The fact this one corrects, when it corrects one.</param>
public sealed record CreateFactRequest(
    long AssetId, string Kind, string Answer, RegionDto? Region = null, long? PersonId = null,
    long? Replaces = null, long? FromFinding = null, string? By = null);

public sealed record FactDto(
    long Id, Guid Uid, long AssetId, RegionDto? Region, string Kind, string Answer, PersonDto? Person,
    long? Replaces, JsonElement Source, string CreatedBy, DateTime CreatedAt, bool IsCurrent);

public sealed record FactRestoreDto(int FilesRead, int LinesRead, int FactsAdded, int AlreadyThere, int PersonsAdded, int AssetsAddedAsUnknown);
