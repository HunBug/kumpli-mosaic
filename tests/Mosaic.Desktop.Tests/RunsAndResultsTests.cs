using System.Net.Http.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Mosaic.Contracts;
using Mosaic.Desktop.Controls;
using Mosaic.Desktop.Services;
using Mosaic.Desktop.ViewModels;
using Mosaic.Desktop.Views;
using Mosaic.TestKit;

namespace Mosaic.Desktop.Tests;

public class RunsAndResultsTests(PostgresFixture postgres)
{
    private static readonly ToolInfo FaceTool = new("facefinder", "1", ["photo"], ["face"]);

    private static async Task UntilAsync(Func<bool> condition, string what)
    {
        for (var i = 0; i < 200 && !condition(); i++)
        {
            await Task.Delay(25);
            Dispatcher.UIThread.RunJobs();
        }
        Assert.True(condition(), "Waited 5 seconds for: " + what);
    }

    private static void Screenshot(Window window, string name)
    {
        Dispatcher.UIThread.RunJobs();
        var folder = Path.Combine(Fixtures.RepoRoot(), "data", "screenshots");
        Directory.CreateDirectory(folder);
#pragma warning disable CS0618 // The plain overload is enough for a test picture.
        window.CaptureRenderedFrame()!.Save(Path.Combine(folder, name + ".png"));
#pragma warning restore CS0618
    }

    /// <summary>Plays a worker through the API: takes up to <paramref name="max"/> items and "finds" two faces in each, or fails.</summary>
    private static async Task<int> WorkAsync(HttpClient api, int max, bool fail = false)
    {
        await api.PostAsJsonAsync("/runners/hello", new RunnerHelloRequest("the-desk", [FaceTool]));
        var items = await (await api.PostAsJsonAsync("/work/lease", new LeaseRequest("the-desk", max))).Content.ReadFromJsonAsync<List<WorkItem>>();
        foreach (var item in items!)
            await api.PostAsJsonAsync("/work/result", fail
                ? new WorkResult("the-desk", item.RunId, item.AssetId, false, Error: "the model fell over", DurationMs: 40)
                : new WorkResult("the-desk", item.RunId, item.AssetId, true,
                    [new FindingDto("face", new RegionDto([0.30, 0.12, 0.25, 0.30]), 0.93), new FindingDto("face", new RegionDto([0.62, 0.55, 0.2, 0.2]), 0.61)],
                    DurationMs: 250));
        return items.Count;
    }

    [AvaloniaFact]
    public async Task Start_a_run_watch_it_and_see_the_boxes_arrive()
    {
        await using var app = await MosaicApp.StartAsync(postgres, settings: new Dictionary<string, string> { ["Mosaic:MaxAttempts"] = "1" });
        await app.ScanAsync();
        var api = app.CreateClient();
        await api.PostAsJsonAsync("/samples", new CreateSampleRequest("faces", "fixtures", "faces"));
        var client = new MosaicClient(app.CreateClient(), "the test server");
        var main = new MainWindowViewModel(client, new PictureCache(client, Fixtures.NewTempFolder("desktop-cache")));
        var window = new MainWindow { DataContext = main };
        window.Show();
        await UntilAsync(() => main.IsConnected, "the connection");

        // ---- Runs ----
        main.OpenCommand.Execute(main.Places.Single(place => place.Name == "Runs"));
        Assert.Same(main.Runs, main.Current);
        var runs = main.Runs;
        await runs.RefreshAsync();
        // No worker has said hello yet: the place says what to do instead of showing an empty picker.
        Assert.Equal("No tool is known yet. Start a worker: scripts/dev worker", runs.Hint);

        await WorkAsync(api, 0);
        await runs.RefreshAsync();
        Assert.Null(runs.Hint);
        Assert.Equal(("facefinder", true, "faces"), (runs.Tools.Single().Tool.Name, runs.Tools.Single().IsChecked, runs.SelectedSample!.Name));
        Assert.Equal("waiting for work", runs.Runners.Single().Doing);

        runs.SettingsText = "not json";
        await runs.StartCommand.ExecuteAsync(null);
        Assert.StartsWith("The settings must be JSON", runs.Error);
        Assert.Empty(runs.Runs);

        runs.SettingsText = "{\"minScore\": 0.6}";
        await runs.StartCommand.ExecuteAsync(null);
        Assert.Null(runs.Error);
        var row = runs.SelectedRun!;
        Assert.Equal((RunState.Running, 3, 0.0), (row.Run.State, row.Run.Total, row.Progress));
        Assert.True(runs.StopCommand.CanExecute(null));
        Assert.False(runs.ResumeCommand.CanExecute(null));

        Assert.Equal(1, await WorkAsync(api, 1));
        await runs.RefreshAsync();
        Assert.Contains("1 of 3   2 found   0 failed   0.25 s each", runs.SelectedRun!.Numbers);

        await runs.StopCommand.ExecuteAsync(null);
        Assert.Equal(RunState.Stopped, runs.SelectedRun!.Run.State);
        Assert.Equal(0, await WorkAsync(api, 5));           // a stopped run hands out nothing
        await runs.ResumeCommand.ExecuteAsync(null);

        // ---- Results, while the run is going ----
        main.OpenCommand.Execute(main.Places.Single(place => place.Name == "Results"));
        var results = main.Results;
        await results.RefreshAsync();
        Assert.Equal(runs.SelectedRun!.Run.Id, results.SelectedRun!.Run.Id);
        var tiles = results.Rows.SelectMany(r => r.Tiles).ToList();
        Assert.Equal(3, tiles.Count);
        Assert.Equal([2, 0, 0], tiles.Select(tile => tile.Boxes.Count).Order().Reverse());
        Assert.Contains("1 of 3 done.   2 found in 1 of 3 files.", results.Summary);

        Assert.Equal(1, await WorkAsync(api, 1));           // one more picture is done
        Assert.Equal(1, await WorkAsync(api, 1, fail: true));   // and one fails
        await results.RefreshAsync();
        Assert.Equal([2, 2, 0], tiles.Select(tile => tile.Boxes.Count).Order().Reverse());   // the same tiles, now with boxes
        Assert.Contains("done with failures, 3 of 3 done.   4 found in 2 of 3 files.", results.Summary);
        await UntilAsync(() => tiles.All(tile => tile.Thumb.IsCompleted), "the thumbnails");
        Screenshot(window, "results-grid");

        results.OnlyWithFindings = true;
        Assert.Equal(2, results.Rows.SelectMany(r => r.Tiles).Count());

        var withBoxes = results.Rows[0].Tiles[0];
        withBoxes.OpenCommand.Execute(null);
        await UntilAsync(() => results.ViewedPicture!.IsCompleted, "the large picture");
        Assert.EndsWith("2 found", results.ViewedTitle);
        Assert.Equal("face 0.93", withBoxes.Boxes[0].Label);
        Assert.False(withBoxes.Boxes[0].Verified);   // a tool's guess, shown as one
        Screenshot(window, "results-viewer");
        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Assert.False(results.IsViewing);

        // ---- back in Runs: the failure with its reason, retry, delete ----
        main.OpenCommand.Execute(main.Places.Single(place => place.Name == "Runs"));
        await runs.RefreshAsync();
        Assert.Equal("the model fell over", runs.Failures.Single().Error);
        Screenshot(window, "runs");
        await runs.RetryFailedCommand.ExecuteAsync(null);
        Assert.Equal((RunState.Running, 0), (runs.SelectedRun!.Run.State, runs.SelectedRun.Run.Failed));

        await runs.DeleteCommand.ExecuteAsync(null);
        Assert.Empty(runs.Runs);
        Assert.Null(runs.SelectedRun);
        await results.RefreshAsync();
        Assert.Equal("There is no run yet. Start one in the Runs place.", results.Summary);
        Assert.Empty(results.Rows);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_tool_that_gives_labels_has_them_on_the_boxes_in_the_corner_and_as_a_filter()
    {
        await using var app = await MosaicApp.StartAsync(postgres);
        await app.ScanAsync();
        var api = app.CreateClient();
        await api.PostAsJsonAsync("/samples", new CreateSampleRequest("faces", "fixtures", "faces"));
        await api.PostAsJsonAsync("/runners/hello", new RunnerHelloRequest("the-desk", [new ToolInfo("labeller", "1", ["photo"], ["body", "nsfw"])]));
        var sample = (await api.GetFromJsonAsync<List<SampleDto>>("/samples"))!.Single();
        await api.PostAsJsonAsync("/runs", new CreateRunRequest("labeller", sample.Id));
        var items = (await (await api.PostAsJsonAsync("/work/lease", new LeaseRequest("the-desk", 10))).Content.ReadFromJsonAsync<List<WorkItem>>())!
            .OrderBy(item => item.AssetId).ToList();
        static System.Text.Json.JsonElement Data(object data) => System.Text.Json.JsonSerializer.SerializeToElement(data);
        // The first photo: two things seen and a level for the whole photo. The others: only the level "none".
        await api.PostAsJsonAsync("/work/result", new WorkResult("the-desk", items[0].RunId, items[0].AssetId, true,
        [
            new FindingDto("body", new RegionDto([0.3, 0.4, 0.2, 0.2]), 0.81, Data(new { label = "belly, exposed", level = "mild" })),
            new FindingDto("body", new RegionDto([0.3, 0.2, 0.3, 0.2]), 0.66, Data(new { label = "female breast, covered", level = "mild" })),
            new FindingDto("nsfw", null, 0.81, Data(new { label = "level: mild", level = "mild" })),
        ]));
        foreach (var item in items.Skip(1))
            await api.PostAsJsonAsync("/work/result", new WorkResult("the-desk", item.RunId, item.AssetId, true,
                [new FindingDto("nsfw", null, 0, Data(new { label = "level: none", level = "none" }))]));

        var client = new MosaicClient(app.CreateClient(), "the test server");
        var main = new MainWindowViewModel(client, new PictureCache(client, Fixtures.NewTempFolder("desktop-cache")));
        var window = new MainWindow { DataContext = main };
        window.Show();
        await UntilAsync(() => main.IsConnected, "the connection");
        main.OpenCommand.Execute(main.Places.Single(place => place.Name == "Results"));
        var results = main.Results;
        await UntilAsync(() => results.Labels.Count > 1, "the labels of the run");

        Assert.Equal(["(every label)", "belly, exposed  (1)", "female breast, covered  (1)", "level: mild  (1)", "level: none  (2)"], results.Labels.Select(choice => choice.Title));
        var tiles = results.Rows.SelectMany(row => row.Tiles).ToList();
        Assert.Equal(["mild", "none", "none"], tiles.Select(tile => tile.Badge));
        Assert.Equal(["belly, exposed 0.81", "female breast, covered 0.66"], tiles[0].Boxes.Select(box => box.Label));
        // The filter: only the files with that label.
        results.SelectedLabel = results.Labels.Single(choice => choice.Label == "level: none");
        Assert.Equal(tiles.Skip(1), results.Rows.SelectMany(row => row.Tiles));
        results.SelectedLabel = results.Labels.Single(choice => choice.Label == "belly, exposed");
        Assert.Same(tiles[0], results.Rows.SelectMany(row => row.Tiles).Single());
        tiles[0].OpenCommand.Execute(null);
        Assert.EndsWith("2 found   level: mild 0.81", results.ViewedTitle);
        results.SelectedLabel = results.Labels[0];
        Assert.Equal(3, results.Rows.SelectMany(row => row.Tiles).Count());
        // A run of a tool without labels has no label picker.
        Assert.True(results.HasLabels);
        window.Close();
    }

    [Fact]
    public void Boxes_follow_the_picture_whether_it_is_fitted_or_fills_the_tile()
    {
        // A wide picture fitted into a square: bands above and below.
        Assert.Equal(new Rect(0, 25, 100, 50), PictureFit.Rect(new Size(100, 100), new Size(400, 200), fill: false));
        // The same picture filling the square: the sides are cut off.
        Assert.Equal(new Rect(-50, 0, 200, 100), PictureFit.Rect(new Size(100, 100), new Size(400, 200), fill: true));
        // A tall picture fitted: bands left and right.
        Assert.Equal(new Rect(25, 0, 50, 100), PictureFit.Rect(new Size(100, 100), new Size(200, 400), fill: false));
        Assert.Equal(default, PictureFit.Rect(new Size(100, 100), new Size(0, 0), fill: false));
    }
}
