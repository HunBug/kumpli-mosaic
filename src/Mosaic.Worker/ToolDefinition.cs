using System.Text.Json;
using Mosaic.Contracts;

namespace Mosaic.Worker;

/// <summary>A tool as its tool.json describes it.</summary>
public sealed record ToolDefinition(
    string Name, string Version, IReadOnlyList<string> Reads, IReadOnlyList<string> Finds, int GpuMemoryMb,
    IReadOnlyList<string> Command, int StartTimeoutSeconds, int ItemTimeoutSeconds, string Folder)
{
    private sealed record FileShape(
        string? Name, string? Version, List<string>? Reads, List<string>? Finds, int GpuMemoryMb,
        List<string>? Command, int? StartTimeoutSeconds, int? ItemTimeoutSeconds);

    public ToolInfo Info => new(Name, Version, Reads, Finds, GpuMemoryMb);

    /// <summary>Every folder below <paramref name="toolsDir"/> that holds a usable tool.json.</summary>
    public static IReadOnlyList<ToolDefinition> LoadAll(string toolsDir, Action<string> onProblem)
    {
        var tools = new List<ToolDefinition>();
        if (!Directory.Exists(toolsDir))
        {
            onProblem($"The tools folder {toolsDir} does not exist.");
            return tools;
        }
        foreach (var folder in Directory.GetDirectories(toolsDir).Order(StringComparer.Ordinal))
        {
            var file = Path.Combine(folder, "tool.json");
            if (!File.Exists(file)) continue;
            try
            {
                var shape = JsonSerializer.Deserialize<FileShape>(File.ReadAllText(file), JsonSerializerOptions.Web)!;
                if (string.IsNullOrWhiteSpace(shape.Name) || string.IsNullOrWhiteSpace(shape.Version)
                    || shape.Command is not { Count: > 0 } || shape.Reads is not { Count: > 0 } || shape.Finds is not { Count: > 0 })
                {
                    onProblem($"{file}: name, version, reads, finds and command are all needed.");
                    continue;
                }
                tools.Add(new ToolDefinition(shape.Name, shape.Version, shape.Reads, shape.Finds, shape.GpuMemoryMb,
                    shape.Command, shape.StartTimeoutSeconds ?? 120, shape.ItemTimeoutSeconds ?? 120, Path.GetFullPath(folder)));
            }
            catch (JsonException e)
            {
                onProblem($"{file}: {e.Message}");
            }
        }
        return tools;
    }
}
