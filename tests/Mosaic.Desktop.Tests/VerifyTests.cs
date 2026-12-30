using System.Net.Http.Json;
using Avalonia;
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

public class VerifyTests(PostgresFixture postgres)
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

    /// <summary>A finished run that found two faces in each of the three pictures, with six different scores.</summary>
    private static async Task RunAsync(HttpClient api)
    {
        await api.PostAsJsonAsync("/samples", new CreateSampleRequest("faces", "fixtures", "faces"));
        await api.PostAsJsonAsync("/runners/hello", new RunnerHelloRequest("the-desk", [new ToolInfo("facefinder", "1", ["photo"], ["face"])]));
        var sample = (await api.GetFromJsonAsync<List<SampleDto>>("/samples"))!.Single();
        await api.PostAsJsonAsync("/runs", new CreateRunRequest("facefinder", sample.Id));
        var items = await (await api.PostAsJsonAsync("/work/lease", new LeaseRequest("the-desk", 10))).Content.ReadFromJsonAsync<List<WorkItem>>();
        var n = 0;
        foreach (var item in items!.OrderBy(item => item.AssetId))
        {
            await api.PostAsJsonAsync("/work/result", new WorkResult("the-desk", item.RunId, item.AssetId, true,
            [
                new FindingDto("face", new RegionDto([0.35, 0.14, 0.25, 0.21]), 0.90 + n * 0.01),
                new FindingDto("face", new RegionDto([0.62, 0.55, 0.2, 0.2]), 0.50 + n * 0.01),
            ]));
            n++;
        }
    }

    private static async Task<List<FactDto>> FactsAsync(HttpClient api, long assetId, bool history = false) =>
        (await api.GetFromJsonAsync<List<FactDto>>($"/assets/{assetId}/facts?history={history}"))!;

    [AvaloniaFact]
    public async Task Go_through_the_faces_with_the_keys_and_every_answer_is_a_fact()
    {
        await using var app = await MosaicApp.StartAsync(postgres);
        await app.ScanAsync();
        var api = app.CreateClient();
        await RunAsync(api);
        var client = new MosaicClient(app.CreateClient(), "the test server", "boo");
        var main = new MainWindowViewModel(client, new PictureCache(client, Fixtures.NewTempFolder("desktop-cache")));
        var window = new MainWindow { DataContext = main };
        window.Show();
        await UntilAsync(() => main.IsConnected, "the connection");

        main.OpenCommand.Execute(main.Places.Single(place => place.Name == "Verify"));
        var verify = main.Verify;
        await UntilAsync(() => verify.Rows.Count > 0, "the faces");
        var tiles = verify.Rows.SelectMany(row => row.Tiles).ToList();

        // The least certain first, all still guesses.
        Assert.Equal([0.50, 0.51, 0.52, 0.90, 0.91, 0.92], tiles.Select(tile => Math.Round(tile.Score!.Value, 2)));
        Assert.All(tiles, tile => Assert.True(tile.IsGuess));
        Assert.Same(tiles[0], verify.Current);
        Assert.Equal("0 of 6 judged: 0 faces, 0 not faces.   0 named.   0 drawn by hand.", verify.Summary);
        Assert.Equal(2, verify.CurrentBoxes.Count);                      // both faces of that photo
        Assert.Single(verify.CurrentBoxes, box => box.Current);

        // ---- N: not a face. Y: a face. Each moves on. ----
        window.KeyPressQwerty(PhysicalKey.N, RawInputModifiers.None);
        await UntilAsync(() => tiles[0].IsNotFace, "the rejection");
        Assert.Same(tiles[1], verify.Current);
        window.KeyPressQwerty(PhysicalKey.Y, RawInputModifiers.None);
        await UntilAsync(() => tiles[1].IsFace, "the confirmation");
        Assert.Same(tiles[2], verify.Current);
        var no = (await FactsAsync(api, tiles[0].Asset.Id)).Single();
        Assert.Equal(("face", "no", "boo"), (no.Kind, no.Answer, no.CreatedBy));
        Assert.Equal("facefinder", no.Source.GetProperty("tool").GetString());   // where the box came from is kept
        Assert.Equal("2 of 6 judged: 1 faces, 1 not faces.   0 named.   0 drawn by hand.", verify.Summary);
        // Judging never moves the tiles: all six are still where they were.
        Assert.Equal(tiles, verify.Rows.SelectMany(row => row.Tiles));

        // ---- Space skips, the arrow goes back, U takes the last answer back ----
        window.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None);
        Assert.Same(tiles[3], verify.Current);
        window.KeyPressQwerty(PhysicalKey.ArrowLeft, RawInputModifiers.None);
        Assert.Same(tiles[2], verify.Current);
        window.KeyPressQwerty(PhysicalKey.U, RawInputModifiers.None);
        await UntilAsync(() => tiles[1].IsGuess, "the undo");
        Assert.Same(tiles[1], verify.Current);                           // back on the face it was about
        Assert.Empty(await FactsAsync(api, tiles[1].Asset.Id));
        Assert.Equal(["yes", "withdrawn"], (await FactsAsync(api, tiles[1].Asset.Id, history: true)).Select(f => f.Answer));   // nothing was removed

        // ---- A name: P, type, Enter. It says "a face" too, and makes the person when new. ----
        window.KeyPressQwerty(PhysicalKey.P, RawInputModifiers.None);
        window.KeyTextInput("Lisa");
        await UntilAsync(() => verify.NameText == "Lisa", "the typed name");
        Assert.True(tiles[1].IsGuess);                                   // the letters were letters, not answers
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        await UntilAsync(() => tiles[1].Person is not null, "the name");
        Assert.Equal((true, "Lisa", ""), (tiles[1].IsFace, tiles[1].Caption, verify.NameText));
        Assert.Same(tiles[2], verify.Current);
        Assert.Equal(["face", "person"], (await FactsAsync(api, tiles[1].Asset.Id)).Select(f => f.Kind));

        // The next one: two letters are enough when the person is known.
        verify.NameText = "li";
        Assert.Equal(["Lisa"], verify.Suggestions.Select(p => p.Name));
        await verify.NameCommand.ExecuteAsync(null);
        Assert.Equal("Lisa", tiles[2].Caption);
        Assert.Single((await api.GetFromJsonAsync<List<PersonDto>>("/persons"))!);
        // Ctrl+Enter: another person with a name that is already there.
        verify.NameText = "Lisa";
        await verify.NameNewCommand.ExecuteAsync(null);
        Assert.Equal(2, (await api.GetFromJsonAsync<List<PersonDto>>("/persons"))!.Count);
        Assert.NotEqual(tiles[2].Person!.Person!.Id, tiles[3].Person!.Person!.Id);

        // ---- Changing my mind: the named face is not a face after all. The old facts stay in the history. ----
        tiles[2].SelectCommand.Execute(null);
        await verify.RejectCommand.ExecuteAsync(null);
        Assert.Equal((true, null, "not a face"), (tiles[2].IsNotFace, tiles[2].Person, tiles[2].Caption));
        Assert.Equal(["no"], (await FactsAsync(api, tiles[2].Asset.Id)).Where(f => f.Region!.Box![0] > 0.5).Select(f => f.Answer));

        // ---- A face the tool missed, drawn on the photo ----
        tiles[4].SelectCommand.Execute(null);
        await verify.DrawnCommand.ExecuteAsync(new BoxMark(0.05, 0.6, 0.2, 0.25));
        var drawn = verify.Current!;
        Assert.Equal((null, true, "drawn by hand"), (drawn.FindingId, drawn.IsFace, drawn.Caption));
        Assert.Equal(7, verify.Rows.SelectMany(row => row.Tiles).Count());
        Assert.Same(drawn, verify.Rows.SelectMany(row => row.Tiles).ElementAt(5));   // right after the face it was drawn beside
        Assert.Equal(3, verify.CurrentBoxes.Count);
        Assert.EndsWith("1 drawn by hand.", verify.Summary);
        await UntilAsync(() => verify.CurrentPicture!.IsCompleted && tiles.All(tile => tile.Crop.IsCompleted) && drawn.Crop.IsCompleted, "the pictures");
        Assert.All(tiles.Append(drawn), tile => Assert.Null(tile.Problem));
        Screenshot(window, "verify");

        // Undo takes the drawn face away again.
        await verify.UndoCommand.ExecuteAsync(null);
        Assert.Equal(6, verify.Rows.SelectMany(row => row.Tiles).Count());
        Assert.DoesNotContain(await FactsAsync(api, tiles[4].Asset.Id), f => f.Region!.Box![0] < 0.1);
        await verify.DrawnCommand.ExecuteAsync(new BoxMark(0.05, 0.6, 0.2, 0.25));   // and once more, to stay

        // ---- Loaded again, everything said is still there, and only the open ones are shown ----
        await verify.RefreshCommand.ExecuteAsync(null);
        var again = verify.Rows.SelectMany(row => row.Tiles).ToList();
        Assert.Equal(2, again.Count);
        Assert.All(again, tile => Assert.True(tile.IsGuess));
        Assert.Equal("5 of 7 judged: 3 faces, 2 not faces.   2 named.   1 drawn by hand.", verify.Summary);
        verify.OnlyUnjudged = false;
        var all = verify.Rows.SelectMany(row => row.Tiles).ToList();
        Assert.Equal(7, all.Count);
        Assert.Null(all[^1].FindingId);                                  // what was drawn by hand comes last
        Assert.Equal(["Lisa", "Lisa"], all.Where(tile => tile.Person is not null).Select(tile => tile.Caption));
        window.Close();
    }

    [Fact]
    public void A_drag_on_the_photo_becomes_a_box_of_the_picture()
    {
        var picture = new Rect(25, 0, 50, 100);   // a tall picture in a square control
        var box = PictureFit.Box(new Rect(30, 10, 20, 30), picture)!;
        Assert.Equal((0.1, 0.1, 0.4, 0.3), (Math.Round(box.X, 6), Math.Round(box.Y, 6), Math.Round(box.Width, 6), Math.Round(box.Height, 6)));
        // Dragged over the edge: cut to the picture.
        var cut = PictureFit.Box(new Rect(10, 80, 40, 50), picture)!;
        Assert.Equal((0.0, 0.8, 0.5, 0.2), (Math.Round(cut.X, 6), Math.Round(cut.Y, 6), Math.Round(cut.Width, 6), Math.Round(cut.Height, 6)));
        Assert.Null(PictureFit.Box(new Rect(40, 40, 2, 3), picture));     // a click, not a box
        Assert.Null(PictureFit.Box(new Rect(0, 0, 20, 20), picture));     // beside the picture
    }
}
