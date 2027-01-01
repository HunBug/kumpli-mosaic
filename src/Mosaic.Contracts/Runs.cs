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

/// <summary>The numbers a model gives for a finding. Only vectors of the same model can be compared.</summary>
public sealed record EmbeddingDto(string Model, IReadOnlyList<float> Vector);

public sealed record FindingDto(string Kind, RegionDto? Region = null, double? Score = null, JsonElement? Data = null, EmbeddingDto? Embedding = null);

/// <param name="EmbeddingModel">Set when the finding has an embedding. The vector itself is not sent with lists.</param>
public sealed record StoredFindingDto(long Id, long RunId, long AssetId, string Kind, RegionDto? Region, double? Score, JsonElement Data, string? EmbeddingModel = null);

public sealed record CreateRunRequest(string Tool, long SampleId, string? ToolVersion = null, JsonElement? Settings = null, string? Note = null);

public sealed record RunDto(
    long Id, string Tool, string ToolVersion, long SampleId, string SampleName, string Kind, string State, DateTime CreatedAt,
    int Total, int Waiting, int Working, int Done, int Failed, int Findings, double? AverageMs, JsonElement Settings, string? Note);

/// <summary>What a run is for. One run per kind of finding can be the one the views use.</summary>
public static class RunKind
{
    public const string Experiment = "experiment";
    /// <summary>The run the views show: its guesses fill in wherever a person has not said anything.</summary>
    public const string Promoted = "promoted";
}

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

/// <param name="Tools">Names of the tools the runner can start right now (enough GPU memory free). Null: all it has.</param>
public sealed record LeaseRequest(string Runner, int Max = 1, IReadOnlyList<string>? Tools = null);

/// <summary>One piece of work handed to a runner: one asset for one run.</summary>
public sealed record WorkItem(long RunId, long AssetId, string Sha256, string MediaType, string Tool, string ToolVersion, JsonElement Settings);

public sealed record WorkResult(
    string Runner, long RunId, long AssetId, bool Ok, IReadOnlyList<FindingDto>? Findings = null, string? Error = null, int DurationMs = 0);

/// <summary>Tools the server runs itself, because they work on a whole run and not file by file.</summary>
public static class BuiltInTool
{
    /// <summary>Groups the faces of a run by their embeddings. Its findings are of kind "group".</summary>
    public const string GroupFaces = "group-faces";
    /// <summary>Our own model for the level of a photo, trained on the levels a person gave. Its findings are of kind "nsfw".</summary>
    public const string OwnLevels = "own-levels";
}

/// <summary>The ways the server can group faces. The method is the version of the grouping run.</summary>
public static class GroupMethod
{
    /// <summary>Density grouping (DBSCAN): faces chained through near neighbours are one group.</summary>
    public const string Density = "dbscan-1";
    /// <summary>Chinese whispers: every face takes the group most of its neighbours have.</summary>
    public const string Whispers = "whispers-1";
}

/// <param name="MaxDistance">How far apart two faces may be and still be neighbours (cosine distance, 0 to 2). Empty: the usual value for the model.</param>
/// <param name="MinFaces">How many faces near each other make a group. Empty: 3.</param>
/// <param name="Method">One of <see cref="GroupMethod"/>. Empty: density.</param>
/// <param name="MinSize">Faces whose box is smaller than this part of the photo are left out: small faces have poor embeddings. Empty: none is left out.</param>
public sealed record GroupRequest(double? MaxDistance = null, int? MinFaces = null, string? Method = null, double? MinSize = null);

/// <summary>What grouping a run's faces gave. The grouping is a run of its own, so it can be redone and deleted.</summary>
/// <param name="Run">The grouping run.</param>
/// <param name="Faces">Faces of the source run that have an embedding and are large enough.</param>
/// <param name="Grouped">How many of them are in a group.</param>
/// <param name="Right">Pairs of named faces of one person that are in one group. With the next two: how good the grouping is, from what a person has named.</param>
/// <param name="WronglyJoined">Pairs of faces of two different persons in one group.</param>
/// <param name="WronglySplit">Pairs of faces of one person not in one group.</param>
public sealed record GroupingDto(RunDto Run, long SourceRun, string Model, double MaxDistance, int MinFaces, int Faces, int Groups, int Grouped, int Largest,
    string Method = GroupMethod.Density, double MinSize = 0, int Right = 0, int WronglyJoined = 0, int WronglySplit = 0);
