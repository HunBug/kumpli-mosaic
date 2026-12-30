using System.Net.Http.Json;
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

public class CompareTests(PostgresFixture postgres)
{
    private static readonly ToolInfo[] TwoTools = [new("alpha", "1", ["photo"], ["face"]), new("beta", "1", ["photo"], ["face"])];
    private static readonly double[] Face = [0.30, 0.12, 0.25, 0.30];
    private static readonly double[] FaceDrawnLarger = [0.28, 0.10, 0.29, 0.34];
    private static readonly double[] Corner = [0.62, 0.55, 0.2, 0.2];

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

    /// <summary>Plays a worker that has both tools: alpha finds the face in every picture, beta draws it larger
    /// and also finds something in the corner of the first picture it gets.</summary>
    private static async Task WorkAsync(HttpClient api)
    {
        var items = await (await api.PostAsJsonAsync("/work/lease", new LeaseRequest("the-desk", 20))).Content.ReadFromJsonAsync<List<WorkItem>>();
        var betaSeen = 0;
        foreach (var item in items!)
        {
            FindingDto[] found = item.Tool == "alpha" ? [new("face", new RegionDto(Face), 0.93)]
                : betaSeen++ == 0 ? [new("face", new RegionDto(FaceDrawnLarger), 0.88), new("face", new RegionDto(Corner), 0.61)]
                : [new("face", new RegionDto(FaceDrawnLarger), 0.88)];
            await api.PostAsJsonAsync("/work/result", new WorkResult("the-desk", item.RunId, item.AssetId, true, found, DurationMs: item.Tool == "alpha" ? 2000 : 300));
        }
    }

    [AvaloniaFact]
    public async Task Tick_two_tools_start_them_together_and_see_where_they_differ()
    {
        await using var app = await MosaicApp.StartAsync(postgres);
        await app.ScanAsync();
        var api = app.CreateClient();
        await api.PostAsJsonAsync("/samples", new CreateSampleRequest("faces", "fixtures", "faces"));
        await api.PostAsJsonAsync("/runners/hello", new RunnerHelloRequest("the-desk", TwoTools));
        var client = new MosaicClient(app.CreateClient(), "the test server");
        var main = new MainWindowViewModel(client, new PictureCache(client, Fixtures.NewTempFolder("desktop-cache")));
        var window = new MainWindow { DataContext = main };
        window.Show();
        await UntilAsync(() => main.IsConnected, "the connection");

        // ---- Compare with nothing to compare says what to do ----
        var compare = main.Compare;
        await compare.RefreshAsync();
        Assert.StartsWith("Comparing needs two runs.", compare.Summary);

        // ---- Runs: two ticks, one Start, two runs on the same sample ----
        var runs = main.Runs;
        await runs.RefreshAsync();
        Assert.Equal([("alpha", true), ("beta", false)], runs.Tools.Select(choice => (choice.Tool.Name, choice.IsChecked)));
        runs.Tools[0].IsChecked = false;
        await runs.StartCommand.ExecuteAsync(null);
        Assert.Equal("Tick at least one tool and pick a sample first.", runs.Error);
        runs.Tools[0].IsChecked = runs.Tools[1].IsChecked = true;
        await runs.StartCommand.ExecuteAsync(null);
        Assert.Null(runs.Error);
        Assert.Equal(["beta", "alpha"], runs.Runs.Select(row => row.Run.Tool));   // newest first
        Assert.Equal("alpha", runs.SelectedRun!.Run.Tool);
        Assert.All(runs.Runs, row => Assert.Equal(("faces", 3), (row.Run.SampleName, row.Run.Total)));
        await runs.RefreshAsync();
        Assert.Equal([true, true], runs.Tools.Select(choice => choice.IsChecked));   // the ticks stay
        // Kept as the default: another start of the app ticks the same tools.
        await runs.KeepAsDefaultCommand.ExecuteAsync(null);
        Assert.Equal("Default from now on: alpha, beta", runs.DefaultNote);
        var nextTime = new RunsViewModel(client);
        await nextTime.RefreshAsync();
        Assert.Equal([true, true], nextTime.Tools.Select(choice => choice.IsChecked));

        // ---- Compare while nothing is done, then when all is ----
        main.OpenCommand.Execute(main.Places.Single(place => place.Name == "Compare"));
        Assert.Same(compare, main.Current);
        await compare.RefreshAsync();
        Assert.Equal(("alpha", "beta"), (compare.First!.Run.Tool, compare.Second!.Run.Tool));   // picked without asking
        Assert.StartsWith("0 files done by both.", compare.Summary);
        Assert.EndsWith("Still running.", compare.Summary);

        await WorkAsync(api);
        await compare.RefreshAsync();
        Assert.Equal("3 files done by both.   Both found 3 (boxes overlap 0.76 on average), only the first 0, only the second 1.   They differ in 1 file; 1 differences in 1 files are not judged yet.", compare.Summary);
        Assert.Contains("alpha 1   3 found in the compared files   2.00 s each", compare.FirstLine);
        Assert.Contains("beta 1   4 found in the compared files   0.30 s each", compare.SecondLine);

        Assert.EndsWith("(nothing judged yet)", compare.FirstLine);

        // ---- "Which of the two is right?" J opens Verify on exactly the differences ----
        var differing = compare.Rows.SelectMany(row => row.Tiles).Single().Asset.Id;

        // ---- The slider hides small boxes: here the only difference, so the two no longer differ ----
        compare.Sizes.MinPercent = 15;      // the corner thing is 20 % of the photo: still shown
        Assert.Single(compare.Rows.SelectMany(row => row.Tiles));
        Assert.Null(compare.SizeNote);
        compare.Sizes.MinPercent = 25;      // now it is too small; the faces (30 %) are still shown
        Assert.Empty(compare.Rows);
        Assert.StartsWith("1 small boxes hidden.   Shown: 0 only the first, 0 only the second, 0 not judged yet.", compare.SizeNote);
        compare.Sizes.MinPercent = 0;
        Assert.Single(compare.Rows.SelectMany(row => row.Tiles));
        window.KeyPressQwerty(PhysicalKey.J, RawInputModifiers.None);
        var verify = main.Verify;
        Assert.Same(verify, main.Current);
        await UntilAsync(() => verify.Rows.Count > 0, "the differences");
        Assert.True(verify.IsPair);
        Assert.Equal(("alpha", "beta"), (verify.SelectedRun!.Run.Tool, verify.Other!.Run.Tool));
        var difference = verify.Rows.SelectMany(row => row.Tiles).Single();   // what both found is left out
        Assert.Equal((ComparedSide.Second, true, "only 2nd 0.61"), (difference.Side, difference.IsGuessOfSecond, difference.Caption));
        Assert.Equal("0 of 1 differences judged: 0 faces, 0 not faces, 0 ignored.   0 named.   0 drawn by hand.   3 left out.", verify.Summary);
        Assert.Matches(@"^1 of 1   .+   only #\d+ beta  0\.61$", verify.CurrentTitle);
        Assert.Equal([BoxSide.OnlySecond, BoxSide.Both], verify.CurrentBoxes.Select(box => box.Side));   // the other box of the photo is drawn too
        await UntilAsync(() => verify.CurrentPicture!.IsCompleted && difference.Crop.IsCompleted, "the pictures of the difference");
        Screenshot(window, "verify-differences");
        // The corner thing is not a face: beta was wrong there. The face both found is one.
        window.KeyPressQwerty(PhysicalKey.N, RawInputModifiers.None);
        await UntilAsync(() => difference.IsNotFace, "the answer to the difference");
        verify.OnlyDifferences = false;
        Assert.Equal(4, verify.Rows.SelectMany(row => row.Tiles).Count());   // now also what both found (the judged one stays in place)
        await api.PostAsJsonAsync("/facts", new CreateFactRequest(differing, "face", "yes", new RegionDto(Face), By: "boo"));

        // ---- Back in Compare: nothing is open any more, and both runs have numbers ----
        main.OpenCommand.Execute(main.Places.Single(place => place.Name == "Compare"));
        await UntilAsync(() => compare.Summary.Contains("0 differences in 0 files are not judged yet"), "the judged comparison");
        Assert.Empty(compare.Rows);
        compare.ShowIndex = 1;
        compare.SwapCommand.Execute(null);
        await UntilAsync(() => compare.FirstLine?.Contains("beta") == true && compare.FirstLine.Contains("judged:"), "the scores");
        Assert.EndsWith("judged: 1 right, 1 wrong, 0 missed   precision 0.50   recall 1.00", compare.FirstLine);
        Assert.EndsWith("judged: 1 right, 0 wrong, 0 missed   precision 1.00   recall 1.00", compare.SecondLine);
        compare.SwapCommand.Execute(null);
        await UntilAsync(() => compare.FirstLine?.Contains("alpha") == true && compare.FirstLine.Contains("judged:"), "the scores, swapped back");

        // Only the picture they differ in is shown, with what each side has.
        var tile = compare.Rows.SelectMany(row => row.Tiles).Single();
        Assert.Equal("2nd +1  ✓", tile.Badge);
        Assert.Equal([BoxSide.Both, BoxSide.OnlySecond], tile.Boxes.Select(box => box.Side));
        Assert.Equal("both, overlap 0.76: a face", tile.Boxes[0].Label);
        Assert.Matches(@"^only #\d+ beta 0\.61: not a face$", tile.Boxes[1].Label);
        Assert.Equal([(true, false), (true, true)], tile.Boxes.Select(box => (box.Verified, box.Rejected)));   // judged: drawn solid
        await UntilAsync(() => tile.Thumb.IsCompleted, "the thumbnail");
        Screenshot(window, "compare-grid");

        tile.OpenCommand.Execute(null);
        await UntilAsync(() => compare.ViewedPicture!.IsCompleted, "the large picture");
        Assert.EndsWith("1 both, 0 only first, 1 only second", compare.ViewedTitle);
        Screenshot(window, "compare-viewer");
        compare.CloseViewerCommand.Execute(null);

        compare.ShowIndex = 2;
        var all = compare.Rows.SelectMany(row => row.Tiles).ToList();
        Assert.Equal(3, all.Count);
        Assert.Same(tile, all[0]);                       // most disagreement first
        Assert.Equal([null, null], all.Skip(1).Select(other => other.Badge));

        // ---- Swapped, the sides change and the numbers follow ----
        compare.SwapCommand.Execute(null);
        await UntilAsync(() => compare.Summary.Contains("only the first 1, only the second 0"), "the swapped comparison");
        Assert.Equal(("beta", "alpha"), (compare.First!.Run.Tool, compare.Second!.Run.Tool));
        Assert.Equal("1st +1  ✓", compare.Rows[0].Tiles[0].Badge);

        compare.Second = compare.First;
        await compare.RefreshAsync();
        Assert.Equal("Pick two different runs.", compare.Summary);
        Assert.Empty(compare.Rows);
        window.Close();
    }
}
