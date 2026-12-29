using System.Diagnostics;
using Mosaic.Contracts;

namespace Mosaic.Worker;

/// <summary>
/// What a runner does, over and over: say hello, take a few items, give each to its tool, send the result.
/// Results go back item by item, so a crash loses at most the item in hand.
/// </summary>
public sealed class RunnerLoop(ServerClient server, IReadOnlyList<ToolDefinition> tools, WorkerOptions options, ILogger<RunnerLoop> logger,
    IGpuProbe? gpu = null) : IAsyncDisposable
{
    private readonly string _name = string.IsNullOrWhiteSpace(options.Name) ? Environment.MachineName.ToLowerInvariant() : options.Name;
    private readonly string _workDir = Path.GetFullPath(options.WorkDir);
    private readonly IGpuProbe _gpu = gpu ?? new NvidiaSmiProbe();
    private readonly HashSet<string> _waitingFor = [];
    private ToolProcess? _running;
    private bool _saidHello;

    public string Name => _name;
    public int ItemsDone { get; private set; }
    public int ItemsFailed { get; private set; }

    public async Task RunAsync(CancellationToken ct)
    {
        logger.LogInformation("Runner {Runner} starts with tools: {Tools}", _name,
            string.Join(", ", tools.Select(t => $"{t.Name}@{t.Version}")));
        while (!ct.IsCancellationRequested)
        {
            try
            {
                if (await RunOnceAsync(ct) == 0) await Task.Delay(TimeSpan.FromSeconds(options.IdleSeconds), ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (Exception e) when (e is HttpRequestException or ServerRefusedException or TaskCanceledException)
            {
                // The server is away or does not know us (it may have been restarted). Greet again later.
                logger.LogWarning("The server cannot be used right now: {Reason}", e.Message);
                _saidHello = false;
                await Task.Delay(TimeSpan.FromSeconds(Math.Max(1, options.IdleSeconds * 2)), ct).ContinueWith(_ => { }, TaskScheduler.Default);
            }
        }
    }

    /// <summary>One round. Returns how many items were handled.</summary>
    public async Task<int> RunOnceAsync(CancellationToken ct)
    {
        if (!_saidHello)
        {
            await server.HelloAsync(_name, [.. tools.Select(t => t.Info)],
                new { machine = Environment.MachineName, cpus = Environment.ProcessorCount }, ct);
            _saidHello = true;
        }

        var startable = StartableTools();
        if (startable.Count == 0) return 0;
        var items = await server.LeaseAsync(_name, options.Batch, startable, ct);
        foreach (var item in items)
        {
            ct.ThrowIfCancellationRequested();
            await OneItemAsync(item, ct);
        }
        return items.Count;
    }

    private async Task OneItemAsync(WorkItem item, CancellationToken ct)
    {
        var clock = Stopwatch.StartNew();
        var folder = Path.Combine(_workDir, $"{item.RunId}-{item.AssetId}");
        WorkResult result;
        try
        {
            var tool = tools.FirstOrDefault(t => t.Name == item.Tool && t.Version == item.ToolVersion)
                ?? throw new ToolItemException($"This runner does not have {item.Tool}@{item.ToolVersion}.");
            var file = await server.DownloadAsync(item, folder, ct);
            var process = await ToolFor(tool, ct);
            var findings = await process.RunAsync($"{item.RunId}-{item.AssetId}", file, item.MediaType, item.Settings, folder, ct);
            result = new WorkResult(_name, item.RunId, item.AssetId, true, findings, DurationMs: (int)clock.ElapsedMilliseconds);
        }
        catch (ToolBrokenException e)
        {
            // Start it fresh for the next item.
            await StopToolAsync();
            result = Failed(item, e.Message, clock);
        }
        catch (Exception e) when (e is ToolItemException or ServerRefusedException or IOException)
        {
            result = Failed(item, e.Message, clock);
        }
        finally
        {
            try
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
            }
            catch (IOException e)
            {
                logger.LogWarning("The work folder {Folder} could not be emptied: {Reason}", folder, e.Message);
            }
        }

        var wanted = await server.SendResultAsync(result, ct);
        if (result.Ok) ItemsDone++; else ItemsFailed++;
        if (!wanted) logger.LogInformation("The server did not want the result of run {RunId}, asset {AssetId} (any more)", item.RunId, item.AssetId);
        else if (!result.Ok) logger.LogWarning("Run {RunId}, asset {AssetId} failed: {Error}", item.RunId, item.AssetId, result.Error);
    }

    /// <summary>
    /// The tools that can work right now. The GPU is shared with other programs, so a tool that needs GPU
    /// memory is only offered when that much is free, or when it is the one already loaded. A machine
    /// without a GPU offers everything: such tools then run on the CPU.
    /// </summary>
    private List<string> StartableTools()
    {
        var free = _gpu.FreeMemoryMb();
        var startable = new List<string>();
        foreach (var tool in tools)
        {
            var loaded = _running is { HasExited: false } running && running.Tool == tool;
            if (tool.GpuMemoryMb == 0 || free is null || loaded || free >= tool.GpuMemoryMb) startable.Add(tool.Name);
            else if (_waitingFor.Add(tool.Name))
                logger.LogWarning("Waiting with {Tool}: it needs {Needed} MB of GPU memory, {Free} MB are free", tool.Name, tool.GpuMemoryMb, free);
        }
        _waitingFor.IntersectWith(tools.Select(t => t.Name).Except(startable));
        return startable;
    }

    private WorkResult Failed(WorkItem item, string error, Stopwatch clock) =>
        new(_name, item.RunId, item.AssetId, false, Error: error, DurationMs: (int)clock.ElapsedMilliseconds);

    /// <summary>The running tool for this item. Only one tool is loaded at a time: a small GPU holds one model.</summary>
    private async Task<ToolProcess> ToolFor(ToolDefinition tool, CancellationToken ct)
    {
        if (_running is { HasExited: false } running && running.Tool == tool) return running;
        await StopToolAsync();
        logger.LogInformation("Starting the tool {Tool}@{Version}", tool.Name, tool.Version);
        return _running = await ToolProcess.StartAsync(tool, logger, ct);
    }

    private async Task StopToolAsync()
    {
        if (_running is null) return;
        await _running.DisposeAsync();
        _running = null;
    }

    public async ValueTask DisposeAsync() => await StopToolAsync();
}
