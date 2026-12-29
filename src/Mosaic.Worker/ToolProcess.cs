using System.Diagnostics;
using System.Text.Json;
using Mosaic.Contracts;

namespace Mosaic.Worker;

/// <summary>The tool answered, and said it could not do this item.</summary>
public sealed class ToolItemException(string message) : Exception(message);

/// <summary>The tool itself is broken: it died, hung or spoke nonsense. It must be started again.</summary>
public sealed class ToolBrokenException(string message) : Exception(message);

/// <summary>
/// One running tool. The worker starts it once and talks to it over standard input and output, one JSON
/// object per line, so a model stays loaded between files.
/// </summary>
public sealed class ToolProcess : IAsyncDisposable
{
    private static readonly JsonSerializerOptions Json = JsonSerializerOptions.Web;

    private sealed record Answer(string? Id, List<FindingDto>? Findings, string? Error, bool Ready);

    private readonly Process _process;
    private readonly ILogger _logger;

    public ToolDefinition Tool { get; }

    private ToolProcess(ToolDefinition tool, Process process, ILogger logger)
    {
        Tool = tool;
        _process = process;
        _logger = logger;
    }

    public bool HasExited => _process.HasExited;

    public static async Task<ToolProcess> StartAsync(ToolDefinition tool, ILogger logger, CancellationToken ct)
    {
        var start = new ProcessStartInfo(tool.Command[0])
        {
            WorkingDirectory = tool.Folder,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var argument in tool.Command.Skip(1)) start.ArgumentList.Add(argument);

        Process process;
        try
        {
            process = Process.Start(start) ?? throw new ToolBrokenException($"The tool {tool.Name} could not be started.");
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or FileNotFoundException)
        {
            throw new ToolBrokenException($"The tool {tool.Name} could not be started: {e.Message}");
        }

        // What a tool says on standard error is its log.
        process.ErrorDataReceived += (_, e) =>
        {
            if (!string.IsNullOrWhiteSpace(e.Data)) logger.LogInformation("[{Tool}] {Line}", tool.Name, e.Data);
        };
        process.BeginErrorReadLine();

        var running = new ToolProcess(tool, process, logger);
        try
        {
            var first = await running.ReadAnswerAsync(TimeSpan.FromSeconds(tool.StartTimeoutSeconds), "getting ready", ct);
            if (!first.Ready) throw new ToolBrokenException($"The tool {tool.Name} did not say it is ready.");
            return running;
        }
        catch
        {
            await running.DisposeAsync();
            throw;
        }
    }

    /// <summary>Gives the tool one file. Throws <see cref="ToolItemException"/> or <see cref="ToolBrokenException"/>.</summary>
    public async Task<IReadOnlyList<FindingDto>> RunAsync(string id, string file, string mediaType, JsonElement settings, string workDir, CancellationToken ct)
    {
        var request = JsonSerializer.Serialize(new { id, file, mediaType, settings, workDir }, Json);
        try
        {
            await _process.StandardInput.WriteLineAsync(request.AsMemory(), ct);
            await _process.StandardInput.FlushAsync(ct);
        }
        catch (IOException)
        {
            throw new ToolBrokenException($"The tool {Tool.Name} has stopped (exit code {ExitCode()}).");
        }

        var answer = await ReadAnswerAsync(TimeSpan.FromSeconds(Tool.ItemTimeoutSeconds), "this item", ct);
        if (answer.Id != id) throw new ToolBrokenException($"The tool {Tool.Name} answered about another item.");
        if (answer.Error is not null) throw new ToolItemException(answer.Error);
        return answer.Findings ?? [];
    }

    private async Task<Answer> ReadAnswerAsync(TimeSpan limit, string doing, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(limit);
        string? line;
        try
        {
            line = await _process.StandardOutput.ReadLineAsync(timeout.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new ToolBrokenException($"The tool {Tool.Name} took longer than {limit.TotalSeconds:0} seconds for {doing}.");
        }
        if (line is null)
        {
            await _process.WaitForExitAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5), CancellationToken.None)
                .ContinueWith(_ => { }, TaskScheduler.Default);
            throw new ToolBrokenException($"The tool {Tool.Name} stopped while {doing} (exit code {ExitCode()}).");
        }
        try
        {
            return JsonSerializer.Deserialize<Answer>(line, Json) ?? throw new JsonException("empty");
        }
        catch (JsonException)
        {
            throw new ToolBrokenException($"The tool {Tool.Name} wrote something that is not an answer: {Shorten(line)}");
        }
    }

    private string ExitCode() => _process.HasExited ? _process.ExitCode.ToString(System.Globalization.CultureInfo.InvariantCulture) : "none yet";

    private static string Shorten(string text) => text.Length <= 200 ? text : text[..200] + "…";

    public async ValueTask DisposeAsync()
    {
        try
        {
            if (!_process.HasExited)
            {
                _process.StandardInput.Close();   // a well-behaved tool ends when its input ends
                using var grace = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                try
                {
                    await _process.WaitForExitAsync(grace.Token);
                }
                catch (OperationCanceledException)
                {
                    _process.Kill(entireProcessTree: true);
                }
            }
        }
        catch (Exception e) when (e is InvalidOperationException or IOException)
        {
            _logger.LogDebug(e, "Stopping the tool {Tool} was not clean", Tool.Name);
        }
        _process.Dispose();
    }
}
