using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Mosaic.Contracts;
using Mosaic.Desktop.Services;

namespace Mosaic.Desktop.ViewModels;

/// <summary>One run as the list shows it.</summary>
public sealed record RunRow(RunDto Run)
{
    public string Title => $"#{Run.Id}  {Run.Tool}  on  {Run.SampleName}" + (IsPromoted ? "  ★" : "");
    public bool IsPromoted => Run.Kind == RunKind.Promoted;
    public bool CanPromote => !IsPromoted && Run.Tool != BuiltInTool.GroupFaces;
    public double Progress => Run.Total == 0 ? 0 : 100.0 * (Run.Done + Run.Failed) / Run.Total;
    public string Numbers => string.Create(CultureInfo.InvariantCulture,
        $"{Run.State}   {Run.Done + Run.Failed} of {Run.Total}   {Run.Findings} found   {Run.Failed} failed") +
        (Run.AverageMs is { } ms ? string.Create(CultureInfo.InvariantCulture, $"   {ms / 1000:0.00} s each") : "");
    public string Detail => $"{Run.Tool} {Run.ToolVersion}   settings {Run.Settings.GetRawText()}";
    public bool CanStop => Run.State == RunState.Running;
    public bool CanResume => Run.State == RunState.Stopped;
    public bool HasFailures => Run.Failed > 0;
}

public sealed record RunnerRow(RunnerDto Runner, DateTime Now)
{
    public string Title => Runner.Name + (Runner.Paused ? "  (paused)" : "");
    public bool IsAway => Now - Runner.LastSeenAt > TimeSpan.FromSeconds(60);
    public string Doing => IsAway ? "not seen for a while"
        : Runner.ItemsInHand > 0 ? $"working on {Runner.ItemsInHand}" : "waiting for work";
    public string Tools => string.Join(", ", Runner.Tools.Select(tool => tool.Name));
}

/// <summary>A tool in the "new run" form, with its tick.</summary>
public sealed partial class ToolChoice(ToolInfo tool) : ObservableObject
{
    public ToolInfo Tool { get; } = tool;

    [ObservableProperty]
    public partial bool IsChecked { get; set; }
}

/// <summary>The Runs place: start a tool on a sample, watch it, stop, resume, retry, delete. Also who the runners are.</summary>
public sealed partial class RunsViewModel(MosaicClient client) : ViewModelBase, IPlace
{
    public override IReadOnlyList<Tip> Tips { get; } =
    [
        new("Tick tools", "one run is started per ticked tool, on the same sample"),
        new("★ Use in the views", "the picked run's guesses are shown in Samples wherever nothing is verified; one run per kind; again to take it back"),
        new("Keep as default", "the ticked tools are ticked again the next time the app starts"),
        new("Click a run", "its failures and buttons (stop, resume, retry, delete)"),
    ];

    private CancellationTokenSource? _watching;

    public ObservableCollection<RunRow> Runs { get; } = [];
    public ObservableCollection<RunnerRow> Runners { get; } = [];
    /// <summary>Every tool a runner has offered. Each ticked one gets its own run when Start is pressed.</summary>
    public ObservableCollection<ToolChoice> Tools { get; } = [];
    public ObservableCollection<SampleDto> Samples { get; } = [];
    public ObservableCollection<RunItemDto> Failures { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StopCommand), nameof(ResumeCommand), nameof(RetryFailedCommand), nameof(DeleteCommand))]
    public partial RunRow? SelectedRun { get; set; }

    [ObservableProperty]
    public partial SampleDto? SelectedSample { get; set; }

    [ObservableProperty]
    public partial string SettingsText { get; set; } = "{}";

    [ObservableProperty]
    public partial string? Error { get; set; }

    [ObservableProperty]
    public partial string? Hint { get; set; }

    public void Enter()
    {
        _watching?.Cancel();
        var watching = _watching = new CancellationTokenSource();
        _ = WatchAsync(watching.Token);
    }

    public void Leave() => _watching?.Cancel();

    /// <summary>Runs change while we look: ask again every second for as long as this place is open.</summary>
    private async Task WatchAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            await RefreshAsync();
            try { await Task.Delay(1000, ct); } catch (OperationCanceledException) { return; }
        }
    }

    /// <summary>What was said about the default tools, when they were just set.</summary>
    [ObservableProperty]
    public partial string? DefaultNote { get; set; }

    /// <summary>The tools ticked now become the ones ticked whenever the app starts.</summary>
    [RelayCommand]
    private async Task KeepAsDefaultAsync()
    {
        try
        {
            var names = Tools.Where(choice => choice.IsChecked).Select(choice => choice.Tool.Name).Distinct().ToList();
            await client.SetDefaultToolsAsync(names);
            DefaultNote = names.Count == 0 ? "No default tools now." : "Default from now on: " + string.Join(", ", names);
        }
        catch (MosaicApiException e)
        {
            Error = e.Message;
        }
    }

    public async Task RefreshAsync()
    {
        try
        {
            var runs = await client.RunsAsync();
            var runners = await client.RunnersAsync();
            var tools = await client.ToolsAsync();
            var samples = await client.SamplesAsync();

            var selected = SelectedRun?.Run.Id;
            if (Replace(Runs, runs.Select(run => new RunRow(run))))
                SelectedRun = Runs.FirstOrDefault(row => row.Run.Id == selected);
            var now = DateTime.UtcNow;
            now = new DateTime(now.Ticks - now.Ticks % TimeSpan.FromSeconds(30).Ticks, DateTimeKind.Utc);   // coarse, so the list is not redrawn every second
            Replace(Runners, runners.Select(runner => new RunnerRow(runner with { LastSeenAt = Coarse(runner.LastSeenAt) }, now)));

            // The pickers keep what is picked when nothing changed, so typing a run's settings is not disturbed.
            // The ticks stay as they are when nothing changed; a tool that is new comes unticked.
            if (!Same(tools, [.. Tools.Select(choice => choice.Tool)]))
            {
                var ticked = Tools.Where(choice => choice.IsChecked).Select(choice => (choice.Tool.Name, choice.Tool.Version)).ToHashSet();
                // The first time, the ticks are the defaults kept on the server.
                if (Tools.Count == 0)
                {
                    var defaults = (await client.DefaultToolsAsync()).ToHashSet();
                    ticked = [.. tools.Where(tool => defaults.Contains(tool.Name)).Select(tool => (tool.Name, tool.Version))];
                }
                Tools.Clear();
                foreach (var tool in tools) Tools.Add(new ToolChoice(tool) { IsChecked = ticked.Contains((tool.Name, tool.Version)) });
                if (!Tools.Any(choice => choice.IsChecked) && Tools.FirstOrDefault() is { } first) first.IsChecked = true;
            }
            var sample = SelectedSample?.Id;
            if (Replace(Samples, samples))
            {
                SelectedSample = Samples.FirstOrDefault(s => s.Id == sample) ?? Samples.FirstOrDefault();
            }
            Hint = Tools.Count == 0 ? "No tool is known yet. Start a worker: scripts/dev worker"
                : Samples.Count == 0 ? "There is no sample yet. Make one in the Samples place." : null;

            if (SelectedRun is { HasFailures: true } failing)
                Replace(Failures, await client.FailedItemsAsync(failing.Run.Id));
            else if (Failures.Count > 0) Failures.Clear();
            if (Error?.StartsWith("The server", StringComparison.Ordinal) == true) Error = null;
        }
        catch (MosaicApiException e)
        {
            Error = e.Message;
        }
    }

    /// <summary>Puts the new list in place only when something really changed, so lists do not flicker or lose their place.</summary>
    private static DateTime Coarse(DateTime value) => new(value.Ticks - value.Ticks % TimeSpan.FromSeconds(30).Ticks, DateTimeKind.Utc);

    private static bool Replace<T>(ObservableCollection<T> target, IEnumerable<T> items)
    {
        var list = items.ToList();
        if (Same(list, target)) return false;
        target.Clear();
        foreach (var item in list) target.Add(item);
        return true;
    }

    // Our shapes hold lists and JSON, which do not compare by value on their own. Their JSON text does.
    private static bool Same<T>(IReadOnlyCollection<T> a, IReadOnlyCollection<T> b) =>
        a.Count == b.Count && JsonSerializer.Serialize(a) == JsonSerializer.Serialize(b);

    [RelayCommand]
    private async Task StartAsync()
    {
        var tools = Tools.Where(choice => choice.IsChecked).Select(choice => choice.Tool).ToList();
        if (tools.Count == 0 || SelectedSample is not { } sample)
        {
            Error = "Tick at least one tool and pick a sample first.";
            return;
        }
        JsonElement settings;
        try
        {
            settings = JsonDocument.Parse(string.IsNullOrWhiteSpace(SettingsText) ? "{}" : SettingsText).RootElement;
            if (settings.ValueKind != JsonValueKind.Object) throw new JsonException();
        }
        catch (JsonException)
        {
            Error = "The settings must be JSON in braces, for example {\"minScore\": 0.6}. Leave {} for the tool's own choices.";
            return;
        }
        await GuardAsync(async () =>
        {
            // One run per ticked tool, on the same sample, so they can be held against each other in Compare.
            long? first = null;
            try
            {
                foreach (var tool in tools)
                {
                    var run = await client.CreateRunAsync(new CreateRunRequest(tool.Name, sample.Id, tool.Version, settings));
                    first ??= run.Id;
                }
            }
            finally
            {
                await RefreshAsync();
                SelectedRun = Runs.FirstOrDefault(row => row.Run.Id == first);
            }
        });
    }

    private bool CanStop() => SelectedRun is { CanStop: true };
    private bool CanResume() => SelectedRun is { CanResume: true };
    private bool HasFailures() => SelectedRun is { HasFailures: true };
    private bool HasSelection() => SelectedRun is not null;

    [RelayCommand(CanExecute = nameof(CanStop))]
    private Task StopAsync() => ActAsync("stop");

    [RelayCommand(CanExecute = nameof(CanResume))]
    private Task ResumeAsync() => ActAsync("resume");

    [RelayCommand(CanExecute = nameof(HasFailures))]
    private Task RetryFailedAsync() => ActAsync("retry-failed");

    private async Task ActAsync(string action)
    {
        if (SelectedRun is not { } row) return;
        await GuardAsync(async () =>
        {
            await client.RunActionAsync(row.Run.Id, action);
            await RefreshAsync();
        });
    }

    /// <summary>Removes the run and everything it found. Facts made from its findings stay.</summary>
    [RelayCommand(CanExecute = nameof(HasSelection))]
    private async Task DeleteAsync()
    {
        if (SelectedRun is not { } row) return;
        await GuardAsync(async () =>
        {
            await client.DeleteRunAsync(row.Run.Id);
            SelectedRun = null;
            await RefreshAsync();
        });
    }

    /// <summary>"Use this run in the views": its guesses are shown wherever a person has not said anything. ★ marks it.</summary>
    [RelayCommand]
    private async Task PromoteAsync()
    {
        if (SelectedRun is not { } row) return;
        await GuardAsync(async () =>
        {
            await client.PromoteRunAsync(row.Run.Id, !row.IsPromoted);
            await RefreshAsync();
        });
    }

    [RelayCommand]
    private void DismissError() => Error = null;

    private async Task GuardAsync(Func<Task> action)
    {
        try
        {
            Error = null;
            await action();
        }
        catch (MosaicApiException e)
        {
            Error = e.Message;
        }
    }
}
