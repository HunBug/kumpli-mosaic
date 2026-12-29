using System.Text.Json;

namespace Mosaic.Contracts;

/// <summary>What a tool says about itself (its tool.json), passed on by the runner that has it.</summary>
public sealed record ToolInfo(string Name, string Version, IReadOnlyList<string> Reads, IReadOnlyList<string> Finds, int GpuMemoryMb = 0);

public sealed record RunnerHelloRequest(string Name, IReadOnlyList<ToolInfo> Tools, JsonElement? Info = null);

public sealed record RunnerDto(
    long Id, string Name, string Trust, bool Paused, DateTime LastSeenAt, IReadOnlyList<ToolInfo> Tools, int ItemsInHand);

public static class RunnerTrust
{
    public const string Home = "home";
    public const string Guest = "guest";
}

/// <summary>The part of an asset something is about. All null: the whole asset.</summary>
/// <param name="Box">x, y, width, height as fractions of the upright picture.</param>
/// <param name="Time">Start and end in seconds, for video and audio.</param>
public sealed record RegionDto(IReadOnlyList<double>? Box = null, IReadOnlyList<double>? Time = null);

public sealed record FindingDto(string Kind, RegionDto? Region = null, double? Score = null, JsonElement? Data = null);

public sealed record StoredFindingDto(long Id, long RunId, long AssetId, string Kind, RegionDto? Region, double? Score, JsonElement Data);

public sealed record CreateRunRequest(string Tool, long SampleId, string? ToolVersion = null, JsonElement? Settings = null, string? Note = null);

public sealed record RunDto(
    long Id, string Tool, string ToolVersion, long SampleId, string SampleName, string Kind, string State, DateTime CreatedAt,
    int Total, int Waiting, int Working, int Done, int Failed, int Findings, double? AverageMs, JsonElement Settings, string? Note);

public static class RunState
{
    public const string Running = "running";
    public const string Stopped = "stopped";
    public const string Done = "done";
    public const string DoneWithFailures = "done with failures";
}

public static class ItemState
{
    public const string Waiting = "waiting";
    public const string Working = "working";
    public const string Done = "done";
    public const string Failed = "failed";
}

public sealed record RunItemDto(long AssetId, string State, int Attempts, string? Runner, int? DurationMs, string? Error);

public sealed record LeaseRequest(string Runner, int Max = 1);

/// <summary>One piece of work handed to a runner: one asset for one run.</summary>
public sealed record WorkItem(long RunId, long AssetId, string Sha256, string MediaType, string Tool, string ToolVersion, JsonElement Settings);

public sealed record WorkResult(
    string Runner, long RunId, long AssetId, bool Ok, IReadOnlyList<FindingDto>? Findings = null, string? Error = null, int DurationMs = 0);
