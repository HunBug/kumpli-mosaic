using System.Net.Http.Json;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Mosaic.Contracts;
using Mosaic.Desktop.Controls;
using Mosaic.Desktop.Services;
using Mosaic.Desktop.ViewModels;
using Mosaic.Desktop.Views;
using Mosaic.TestKit;

namespace Mosaic.Desktop.Tests;

public class LabelsTests(PostgresFixture postgres)
{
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

    private static JsonElement Data(object value) => JsonSerializer.SerializeToElement(value);

    /// <summary>A run of a made-up tool: a level for each of the three pictures (in the order of their ids), and with
    /// <paramref name="boxes"/> two labelled boxes in the first.</summary>
    private static async Task RunAsync(HttpClient api, long sample, string tool, (string Level, double Score)[] says, bool boxes = false)
    {
        await api.PostAsJsonAsync("/runners/hello", new RunnerHelloRequest("r-" + tool, [new ToolInfo(tool, "1", ["photo"], ["nsfw"])]));
        await api.PostAsJsonAsync("/runs", new CreateRunRequest(tool, sample));
        var items = await (await api.PostAsJsonAsync("/work/lease", new LeaseRequest("r-" + tool, 10))).Content.ReadFromJsonAsync<List<WorkItem>>();
        var n = 0;
        foreach (var item in items!.OrderBy(item => item.AssetId))
        {
            var (level, score) = says[n];
            List<FindingDto> findings = [new("nsfw", null, score, Data(new { label = "level: " + level, level }))];
            if (boxes && n == 0)
            {
                findings.Add(new("body", new RegionDto([0.30, 0.10, 0.30, 0.30]), 0.8, Data(new { label = "belly, exposed" })));
                findings.Add(new("body", new RegionDto([0.10, 0.60, 0.20, 0.20]), 0.5, Data(new { label = "feet, covered" })));
            }
            n++;
            var stored = await api.PostAsJsonAsync("/work/result", new WorkResult("r-" + tool, item.RunId, item.AssetId, true, findings));
            Assert.True(stored.IsSuccessStatusCode, await stored.Content.ReadAsStringAsync());
        }
    }

    [AvaloniaFact]
    public async Task Photos_get_levels_with_the_keys_and_boxes_are_said_right_or_wrong()
    {
        await using var app = await MosaicApp.StartAsync(postgres);
        await app.ScanAsync("faces");
        var api = app.CreateClient();
        var sample = (await (await api.PostAsJsonAsync("/samples", new CreateSampleRequest("faces", "fixtures", "faces"))).Content.ReadFromJsonAsync<SampleDto>())!;
        // By asset id: the first is called nude by one tool and plain by the other; the second mild; the third plain.
        await RunAsync(api, sample.Id, "levels", [("nude", 0.90), ("mild", 0.60), ("none", 0.01)], boxes: true);
        await RunAsync(api, sample.Id, "plain", [("none", 0.10), ("nsfw", 0.95), ("none", 0.20)]);

        var client = new MosaicClient(app.CreateClient(), "the test server", "boo");
        var main = new MainWindowViewModel(client, new PictureCache(client, Fixtures.NewTempFolder("desktop-cache")));
        var window = new MainWindow { DataContext = main };
        window.Show();
        await UntilAsync(() => main.IsConnected, "the connection");
        main.OpenCommand.Execute(main.Places.Single(place => place.Name == "Labels"));
        var labels = main.Labels;
        await UntilAsync(() => labels.Rows.Count > 0 && !labels.IsLoading, "the photos");
        List<LabelTileViewModel> Tiles() => [.. labels.Rows.SelectMany(row => row.Tiles)];

        // ---- The likeliest first: the highest score of any tool; the guess is on the photo ----
        var tiles = Tiles();
        Assert.Equal(["nsfw 0.95", "nude 0.90", "none 0.20"], tiles.Select(tile => tile.Badge));
        Assert.All(tiles, tile => Assert.True(tile.IsGuess));
        Assert.Equal(["(every tool: the highest)", "levels", "plain"], labels.Tools.Select(tool => tool.Title));
        Assert.Same(tiles[0], labels.Current);
        Assert.Equal([("levels", "mild", "0.60"), ("plain", "nsfw", "0.95")], labels.Said.Select(said => (said.Tool, said.Level, said.Score)));
        Assert.False(labels.HasLevelScores);
        // By one tool: its own score sorts.
        labels.SelectedTool = labels.Tools[1];
        Assert.Equal(["nude 0.90", "mild 0.60", "none 0.01"], Tiles().Select(tile => tile.Badge));
        labels.OrderIndex = 1;   // where the tools disagree most
        Assert.Equal(0.8, Math.Round(Tiles()[0].Order, 2));
        (labels.OrderIndex, labels.SelectedTool) = (0, labels.Tools[0]);
        tiles = Tiles();
        var (mildOne, nudeOne, plainOne) = (tiles[0], tiles[1], tiles[2]);
        Assert.Same(mildOne, labels.Current);

        // ---- The keys: a level, and on to the next photo without one ----
        window.KeyPressQwerty(PhysicalKey.Digit1, RawInputModifiers.None);
        await UntilAsync(() => mildOne.Level?.Value == "mild" && ReferenceEquals(labels.Current, nudeOne), "mild, and the next photo");
        Assert.Equal(("mild", true, false), (mildOne.Badge, mildOne.IsJudged, mildOne.IsGuess));
        Assert.Equal(3, Tiles().Count);                                      // it stays in the list until the list is made anew
        await UntilAsync(() => labels.CurrentBoxes.Count == 2, "the boxes of the second photo");
        window.KeyPressQwerty(PhysicalKey.Digit2, RawInputModifiers.None);
        await UntilAsync(() => nudeOne.Level?.Value == "nude" && ReferenceEquals(labels.Current, plainOne), "nude, and the next photo");
        window.KeyPressQwerty(PhysicalKey.Digit3, RawInputModifiers.None);
        await UntilAsync(() => plainOne.Level?.Value == "explicit", "a slip");
        Assert.StartsWith("Every photo after this one", labels.Note);
        // A slip: the same key again does nothing, another level corrects it (a new fact replaces the old one).
        var slip = plainOne.Level!.Id;
        window.KeyPressQwerty(PhysicalKey.Digit0, RawInputModifiers.None);
        await UntilAsync(() => plainOne.Level?.Value == "none", "corrected");
        Assert.Equal(slip, plainOne.Level!.Replaces);
        Assert.Equal("faces: 3 photos, 3 with a level (1 none, 1 mild, 1 nude, 0 explicit).   3 in this list.", labels.Summary);

        // ---- The tools against the levels given ----
        Assert.Equal(["levels", "plain"], labels.LevelScores.Select(row => row.Tool));
        var exact = labels.LevelScores[0];
        Assert.Equal(("3", "P 1.00  R 1.00  AP 1.00", "P 1.00  R 1.00  AP 1.00", "–", "1.00"), (exact.Judged, exact.Mild, exact.Nude, exact.Explicit, exact.Exact));
        var rough = labels.LevelScores[1];
        // "plain" calls only the mild photo not plain: for "nude or more" that is wrong, and the nude one is missed.
        Assert.Equal(("P 1.00  R 0.50  AP 0.83", "P 0.00  R 0.00  AP 0.33", "P 0.00  R –  AP –", "–"), (rough.Mild, rough.Nude, rough.Explicit, rough.Exact));
        Assert.Equal([(true, false), (true, false)], labels.Said.Select(said => (said.IsRight, said.IsWrong)));   // on the plain photo both said none

        // ---- Undo: the correction is taken back, the photo is to do again ----
        window.KeyPressQwerty(PhysicalKey.U, RawInputModifiers.None);
        await UntilAsync(() => plainOne.Level is null, "undone");
        Assert.Equal("2", labels.LevelScores[0].Judged);
        window.KeyPressQwerty(PhysicalKey.Digit0, RawInputModifiers.None);
        await UntilAsync(() => plainOne.Level?.Value == "none", "none again");

        // ---- The boxes of a photo: Tab lights one, Y / N say right / wrong, the next without an answer is lit ----
        window.KeyPressQwerty(PhysicalKey.ArrowLeft, RawInputModifiers.None);
        await UntilAsync(() => ReferenceEquals(labels.Current, nudeOne) && labels.CurrentBoxes.Count == 2, "back on the photo with boxes");
        Assert.Equal(["belly, exposed 0.80", "feet, covered 0.50"], labels.CurrentBoxes.Select(box => box.Label));
        Assert.False(labels.HasBox);
        window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);
        Assert.True(labels.CurrentBoxes[0].Current);
        Assert.StartsWith("Box 1 of 2: belly, exposed 0.80.  Right (Y)", labels.BoxText);
        window.KeyPressQwerty(PhysicalKey.N, RawInputModifiers.None);
        await UntilAsync(() => labels.CurrentBoxes[0].Rejected && labels.CurrentBoxes[1].Current, "wrong, and the next box is lit");
        // The second is on the right place but shows something else.
        labels.DrawLabel = "feet, exposed";
        window.KeyPressQwerty(PhysicalKey.R, RawInputModifiers.None);
        await UntilAsync(() => labels.CurrentBoxes.Count == 3 && labels.CurrentBoxes[1].Rejected, "put right");
        Assert.Equal(("feet, exposed", true, false), (labels.CurrentBoxes[2].Label, labels.CurrentBoxes[2].Verified, labels.CurrentBoxes[2].Rejected));
        Assert.False(labels.HasBox);                                         // no box of a tool is left without an answer
        // Something the tools missed is drawn by hand.
        labels.DrawLabel = "female breast, covered";
        await labels.DrawnCommand.ExecuteAsync(new BoxMark(0.6, 0.6, 0.2, 0.2));
        await UntilAsync(() => labels.CurrentBoxes.Count == 4, "the drawn box");
        // The numbers follow in the background: wait for the ones that count the drawn box too.
        await UntilAsync(() => labels.BoxScores.SingleOrDefault()?.Text == "levels: 0 right, 2 wrong, 2 missed.   P 0.00  R 0.00   (0 boxes not judged)", "the score of the boxes");
        Assert.Contains("feet, covered: 0 right, 1 wrong, 0 missed", labels.BoxScores.Single().ByLabel);
        // A click on the first box, and it was right after all.
        labels.PickedCommand.Execute(labels.CurrentBoxes[0]);
        Assert.StartsWith("Box 1 of 4: belly, exposed 0.80.  Said: wrong.", labels.BoxText);
        window.KeyPressQwerty(PhysicalKey.Y, RawInputModifiers.None);
        await UntilAsync(() => labels.CurrentBoxes[0] is { Verified: true, Rejected: false }, "right after all");
        await UntilAsync(() => labels.BoxScores.Single().Text.StartsWith("levels: 1 right, 1 wrong, 2 missed.", StringComparison.Ordinal), "the new score");
        // Undo takes that back: the box has no answer again (not the earlier "wrong"). Once more takes the drawn box back.
        window.KeyPressQwerty(PhysicalKey.U, RawInputModifiers.None);
        await UntilAsync(() => labels.CurrentBoxes.Count == 4 && labels.CurrentBoxes[0] is { Verified: false, Rejected: false }, "the yes undone");
        window.KeyPressQwerty(PhysicalKey.U, RawInputModifiers.None);
        await UntilAsync(() => labels.CurrentBoxes.Count == 3, "the drawn box undone");

        await UntilAsync(() => labels.CurrentPicture!.IsCompleted && Tiles().All(tile => tile.Thumb.IsCompleted), "the pictures");
        Screenshot(window, "labels");

        // ---- Show: Judged lists them all now, To do is empty and says so in numbers; B hides the boxes ----
        window.KeyPressQwerty(PhysicalKey.B, RawInputModifiers.None);
        Assert.Empty(labels.CurrentBoxes);
        window.KeyPressQwerty(PhysicalKey.F5, RawInputModifiers.None);
        await UntilAsync(() => !labels.IsLoading && Tiles().Count == 1 && !tiles.Contains(Tiles()[0]), "loaded again: only the photo in view is kept in To do");
        labels.ShowIndex = 1;
        Assert.Equal(3, Tiles().Count);
        Assert.All(Tiles(), tile => Assert.True(tile.IsJudged));
        Assert.EndsWith("3 in this list.", labels.Summary);

        // ---- For training: how many levels there are against what the model needs, the order that helps it most, and T ----
        Assert.Equal(3, labels.Have.Count);
        Assert.Equal(("mild or more: 2 are, 1 are not.   7 more that are not, and the model can learn this.", false), (labels.Have[0].Text, labels.Have[0].Enough));
        Assert.StartsWith("explicit or more: 0 are, 3 are not.   8 more that are,", labels.Have[2].Text);
        (labels.ShowIndex, labels.OrderIndex) = (2, 3);
        await UntilAsync(() => Tiles().Count == 3 && labels.Error is null, "the most useful first (all have a level here: as in the sample)");
        Assert.False(labels.HasModelNote);
        window.KeyPressQwerty(PhysicalKey.T, RawInputModifiers.None);
        await UntilAsync(() => labels.Error?.StartsWith("No photo of this sample has a whole-photo embedding yet", StringComparison.Ordinal) == true && !labels.IsTraining, "nothing to learn from, said in words");
    }
}
