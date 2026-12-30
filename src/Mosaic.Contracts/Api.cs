namespace Mosaic.Contracts;

// The shapes sent between server, worker and desktop. No logic here.

public sealed record HealthResponse(string Status, bool Database, string Version);

public sealed record ErrorResponse(string Error);

public sealed record ArchiveRootDto(string Name, bool Reachable);

public sealed record StartScanRequest(string Root, string? SubPath = null);

public sealed record ScanDto(
    long Id, string Root, string? SubPath, string State, DateTime StartedAt, DateTime? FinishedAt,
    int FilesSeen, int FilesNew, int FilesUnchanged, int FilesFailed, int PathsMissing, string? Error);

public sealed record ScanFailureDto(string RelPath, string Reason);

public static class ScanState
{
    public const string Waiting = "waiting";
    public const string Running = "running";
    public const string Done = "done";
    public const string Failed = "failed";
}

public sealed record AssetDateDto(string Source, DateTime Value, string? Detail);

public sealed record AssetDto(
    long Id, string Sha256, long Size, string MediaType, string FileName, int? Width, int? Height,
    DateTime? BestDate, string? BestDateSource, string? Folder = null);

public sealed record AssetDetailDto(
    AssetDto Asset, IReadOnlyList<AssetPathDto> Paths, IReadOnlyList<AssetDateDto> Dates, string? ImageError);

public sealed record AssetPathDto(string Root, string RelPath, DateTime? MissingSince);

public sealed record CreateSampleRequest(
    string Name, string Root, string? PathPrefix = null, string? MediaType = null, int? RandomCount = null);

public sealed record SampleDto(long Id, string Name, string Description, int AssetCount, DateTime CreatedAt);

public sealed record PageDto<T>(IReadOnlyList<T> Items, int Total, int Offset);

/// <summary>Sizes in which the server gives an image. Always upright (rotation applied) and JPEG.</summary>
public static class ImageSize
{
    /// <summary>For grids. Longest side 320.</summary>
    public const string Thumb = "thumb";
    /// <summary>For looking at one photo. Longest side 1600.</summary>
    public const string View = "view";
    /// <summary>What tools get. Longest side 2048, so a region means the same for every tool.</summary>
    public const string Work = "work";
}
