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
    /// <param name="tiny">Also a very small box in each picture, as in a crowd.</param>
    /// <param name="alike">The first face of every picture is the same person (alike embeddings); the second is somebody else each time.</param>
    private static async Task RunAsync(HttpClient api, bool tiny = false, bool alike = false)
    {
        EmbeddingDto? Along(int axis, float tilt = 0)
        {
            if (!alike) return null;
            var v = new float[4];
            v[axis] = MathF.Cos(tilt);
            v[(axis + 1) % 4] = MathF.Sin(tilt);
            return new EmbeddingDto("test-model", v);
        }

        await api.PostAsJsonAsync("/samples", new CreateSampleRequest("faces", "fixtures", "faces"));
        await api.PostAsJsonAsync("/runners/hello", new RunnerHelloRequest("the-desk", [new ToolInfo("facefinder", "1", ["photo"], ["face"])]));
        var sample = (await api.GetFromJsonAsync<List<SampleDto>>("/samples"))!.Single();
        await api.PostAsJsonAsync("/runs", new CreateRunRequest("facefinder", sample.Id));
        var items = await (await api.PostAsJsonAsync("/work/lease", new LeaseRequest("the-desk", 10))).Content.ReadFromJsonAsync<List<WorkItem>>();
        var n = 0;
        foreach (var item in items!.OrderBy(item => item.AssetId))
        {
            List<FindingDto> found =
            [
                new FindingDto("face", new RegionDto([0.35, 0.14, 0.25, 0.21]), 0.90 + n * 0.01, Embedding: Along(0, n * 0.05f)),
                new FindingDto("face", new RegionDto([0.62, 0.55, 0.2, 0.2]), 0.50 + n * 0.01, Embedding: Along(n + 1)),
            ];
            if (tiny) found.Add(new FindingDto("face", new RegionDto([0.05, 0.05, 0.03, 0.03]), 0.70));
            await api.PostAsJsonAsync("/work/result", new WorkResult("the-desk", item.RunId, item.AssetId, true, found));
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
        Assert.Equal("0 of 6 faces judged: 0 faces, 0 not faces, 0 ignored.   0 named.   0 drawn by hand.", verify.Summary);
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
        Assert.Equal("2 of 6 faces judged: 1 faces, 1 not faces, 0 ignored.   0 named.   0 drawn by hand.", verify.Summary);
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
        Assert.Equal("5 of 7 faces judged: 3 faces, 2 not faces, 0 ignored.   2 named.   1 drawn by hand.", verify.Summary);
        verify.ShowIndex = 2;
        var all = verify.Rows.SelectMany(row => row.Tiles).ToList();
        Assert.Equal(7, all.Count);
        Assert.Null(all[^1].FindingId);                                  // what was drawn by hand comes last
        Assert.Equal(["Lisa", "Lisa"], all.Where(tile => tile.Person is not null).Select(tile => tile.Caption));
        window.Close();
    }

    [AvaloniaFact]
    public async Task Crowds_and_bad_boxes_ignore_the_rest_of_a_photo_small_faces_left_out_a_box_corrected()
    {
        await using var app = await MosaicApp.StartAsync(postgres);
        await app.ScanAsync();
        var api = app.CreateClient();
        await RunAsync(api, tiny: true);
        var client = new MosaicClient(app.CreateClient(), "the test server", "boo");
        var main = new MainWindowViewModel(client, new PictureCache(client, Fixtures.NewTempFolder("desktop-cache")));
        var window = new MainWindow { DataContext = main };
        window.Show();
        await UntilAsync(() => main.IsConnected, "the connection");
        main.OpenCommand.Execute(main.Places.Single(place => place.Name == "Verify"));
        var verify = main.Verify;
        await UntilAsync(() => verify.Rows.Count > 0, "the faces");
        Assert.Equal(9, verify.Rows.SelectMany(row => row.Tiles).Count());

        // ---- Small faces are left out of the list, and of the photo beside it ----
        verify.Sizes.MinPercent = 4;   // the slider: 4 % of the photo and larger
        Assert.Same(verify.Sizes, main.Compare.Sizes);   // one slider for both places
        Assert.Equal(6, verify.Rows.SelectMany(row => row.Tiles).Count());
        Assert.Equal("0 of 6 faces judged: 0 faces, 0 not faces, 0 ignored.   0 named.   0 drawn by hand.   3 left out.", verify.Summary);
        Assert.Equal(2, verify.CurrentBoxes.Count);

        // ---- Photo by photo: the faces of one photo follow each other, left to right ----
        verify.OrderIndex = 1;
        var tiles = verify.Rows.SelectMany(row => row.Tiles).ToList();
        Assert.Equal([0, 0, 1, 1, 2, 2], tiles.Select(tile => tiles.Select(t => t.Asset.Id).Distinct().ToList().IndexOf(tile.Asset.Id)));
        Assert.True(tiles[0].Region.Box![0] < tiles[1].Region.Box![0]);
        tiles[0].SelectCommand.Execute(null);

        // ---- I: ignore. It is a fact like the others, and U takes it back. ----
        window.KeyPressQwerty(PhysicalKey.I, RawInputModifiers.None);
        await UntilAsync(() => tiles[0].IsIgnored, "the ignore");
        Assert.Equal(("ignored", "ignore"), (tiles[0].Caption, (await FactsAsync(api, tiles[0].Asset.Id)).Single().Answer));
        Assert.Same(tiles[1], verify.Current);
        window.KeyPressQwerty(PhysicalKey.U, RawInputModifiers.None);
        await UntilAsync(() => tiles[0].IsGuess, "the undo of the ignore");

        // ---- Shift+N: none of the rest in this photo is a face. One key, one undo. ----
        window.KeyPressQwerty(PhysicalKey.N, RawInputModifiers.Shift);
        await UntilAsync(() => tiles[0].IsNotFace && tiles[1].IsNotFace, "the rest of the photo rejected");
        Assert.Same(tiles[2], verify.Current);                             // on to the next photo
        Assert.All(tiles.Skip(2), tile => Assert.True(tile.IsGuess));      // only that photo
        Assert.Equal(2, (await FactsAsync(api, tiles[0].Asset.Id)).Count);   // the small one was not in the list: not judged
        window.KeyPressQwerty(PhysicalKey.U, RawInputModifiers.None);
        await UntilAsync(() => tiles[0].IsGuess && tiles[1].IsGuess, "the undo of both");
        Assert.Empty(await FactsAsync(api, tiles[0].Asset.Id));

        // ---- Shift+I after judging the one that matters: the rest of the crowd is ignored ----
        await verify.ConfirmCommand.ExecuteAsync(null);                    // tiles[0]: a face
        window.KeyPressQwerty(PhysicalKey.I, RawInputModifiers.Shift);     // the rest of that photo (tiles[1])
        await UntilAsync(() => tiles[1].IsIgnored, "the rest of the photo ignored");
        Assert.True(tiles[0].IsFace);                                      // what was judged is not touched
        Assert.Same(tiles[2], verify.Current);
        var score = (await api.GetFromJsonAsync<RunScoreDto>($"/runs/{verify.SelectedRun!.Run.Id}/score"))!;
        Assert.Equal((1, 0, 0, 1), (score.Right, score.Wrong, score.Missed, score.Ignored));

        // ---- A click on a box of the photo makes that face the one in question ----
        Assert.Equal(2, verify.CurrentBoxes.Count);
        verify.PickedCommand.Execute(verify.CurrentBoxes.Single(box => !box.Current));
        Assert.Same(tiles[3], verify.Current);
        Assert.Same(verify.CurrentBoxes[1], verify.CurrentBoxes.Single(box => box.Current));
        verify.ShowOthers = false;
        Assert.Single(verify.CurrentBoxes);                                // only the one in question
        verify.ShowOthers = true;

        // ---- The tool's box is not good: draw the right one over it. That answers the guess; the drawn box is the truth. ----
        tiles[2].SelectCommand.Execute(null);
        await verify.DrawnCommand.ExecuteAsync(new BoxMark(0.37, 0.16, 0.25, 0.21));
        Assert.True(tiles[2].IsFace);
        Assert.Equal(6, verify.Rows.SelectMany(row => row.Tiles).Count()); // no new tile: it is the same face
        Assert.Equal(0.37, verify.CurrentBoxes.Single(box => box.Current).X);
        Assert.Equal(0.37, (await FactsAsync(api, tiles[2].Asset.Id)).Single().Region!.Box![0]);
        await UntilAsync(() => verify.CurrentPicture!.IsCompleted && tiles.All(tile => tile.Crop.IsCompleted), "the pictures");
        Screenshot(window, "verify-crowd");

        // ---- Judged apart from to do ----
        verify.ShowIndex = 1;
        Assert.Equal([tiles[0], tiles[1], tiles[2]], verify.Rows.SelectMany(row => row.Tiles));
        verify.ShowIndex = 0;
        Assert.Equal([tiles[2], tiles[3], tiles[4], tiles[5]], verify.Rows.SelectMany(row => row.Tiles));   // the current one stays in sight
        window.Close();
    }

    [AvaloniaFact]
    public async Task Group_the_faces_and_name_a_whole_group_at_once()
    {
        await using var app = await MosaicApp.StartAsync(postgres);
        await app.ScanAsync();
        var api = app.CreateClient();
        await RunAsync(api, alike: true);
        var client = new MosaicClient(app.CreateClient(), "the test server", "boo");
        var main = new MainWindowViewModel(client, new PictureCache(client, Fixtures.NewTempFolder("desktop-cache")));
        var window = new MainWindow { DataContext = main };
        window.Show();
        await UntilAsync(() => main.IsConnected, "the connection");
        main.OpenCommand.Execute(main.Places.Single(place => place.Name == "Verify"));
        var verify = main.Verify;
        await UntilAsync(() => verify.Rows.Count > 0, "the faces");
        Assert.All(verify.Rows.SelectMany(row => row.Tiles), tile => Assert.Null(tile.Group));

        // ---- G: grouped, and shown group by group ----
        window.KeyPressQwerty(PhysicalKey.G, RawInputModifiers.None);
        await UntilAsync(() => verify.Groupings.Count == 1 && verify.Rows.SelectMany(row => row.Tiles).Any(tile => tile.Group is not null) && !verify.IsLoading, "the groups");
        Assert.Matches(@"^#\d+ density: 1 groups, 3 faces in one, the largest 3\.   Nothing named yet to judge it by\.$", verify.GroupNote);
        Assert.Equal(2, verify.OrderIndex);
        var tiles = verify.Rows.SelectMany(row => row.Tiles).ToList();
        Assert.Equal([0, 0, 0, null, null, null], tiles.Select(tile => tile.Group));
        Assert.Equal(["g1", "g1", "g1", null, null, null], tiles.Select(tile => tile.GroupText));

        // ---- A second grouping with the other method: the two are held against each other ----
        verify.GroupMethodIndex = 1;
        await verify.GroupCommand.ExecuteAsync(null);
        await UntilAsync(() => verify.Groupings.Count == 2 && verify.IsGroupPair, "the second grouping");
        await UntilAsync(() => !verify.IsLoading, "the load after it");
        Assert.Equal(("whispers", "density"), (verify.SelectedGrouping!.Method, verify.OtherGrouping!.Method));
        await UntilAsync(() => verify.GroupNote?.Contains("\nagainst #") == true, "the line of the second grouping");
        await UntilAsync(() => verify.Rows.SelectMany(row => row.Tiles).Count() == 6, "the faces again");
        Assert.All(verify.Rows.SelectMany(row => row.Tiles), tile => Assert.False(tile.GroupDiffers));   // here both methods agree
        verify.OnlyGroupDiffers = true;
        Assert.Same(verify.Current, verify.Rows.SelectMany(row => row.Tiles).Single());   // nothing differs: only the face one is on stays in sight
        verify.OnlyGroupDiffers = false;
        var before = verify.Rows[0].Tiles[0];
        verify.OneGroupingCommand.Execute(null);
        await UntilAsync(() => !verify.IsGroupPair && verify.Rows.Count > 0 && !ReferenceEquals(verify.Rows[0].Tiles[0], before)
            && verify.Rows.SelectMany(row => row.Tiles).Count() == 6 && !verify.IsLoading, "one grouping again, loaded anew");
        tiles = verify.Rows.SelectMany(row => row.Tiles).ToList();
        Assert.Equal([0, 0, 0, null, null, null], tiles.Select(tile => tile.Group));
        Assert.EndsWith("group 1: 3 faces", verify.CurrentTitle);
        Assert.Single(verify.Runs);                                         // a grouping is a run, but not one to verify
        Assert.Equal(3, (await api.GetFromJsonAsync<List<RunDto>>("/runs"))!.Count);

        // ---- One of the group is somebody else: taken out first. Then the name goes to the rest, one fact per face. ----
        tiles[2].SelectCommand.Execute(null);
        window.KeyPressQwerty(PhysicalKey.X, RawInputModifiers.None);
        await UntilAsync(() => tiles[2].TakenOut, "the face taken out of the group");
        Assert.Equal(("taken out", true), (tiles[2].Caption, tiles[2].IsGuess));   // still a guess: nothing is said about it being a face
        tiles[0].SelectCommand.Execute(null);
        window.KeyPressQwerty(PhysicalKey.P, RawInputModifiers.None);
        window.KeyTextInput("Maa");
        await UntilAsync(() => verify.NameText == "Maa", "the typed name");
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.Shift);
        await UntilAsync(() => tiles[0].Person is not null && tiles[1].Person is not null && ReferenceEquals(verify.Current, tiles[3]), "the names of the group");
        Assert.Equal([("Maa", true), ("Maa", true), ("taken out", false)], tiles.Take(3).Select(tile => (tile.Caption, tile.IsFace)));
        // The one taken out: a fact says it is not Maa.
        var notMaa = (await FactsAsync(api, tiles[2].Asset.Id)).Single();
        Assert.Equal(("person", "no", "Maa"), (notMaa.Kind, notMaa.Answer, notMaa.Person!.Name));
        Assert.All(tiles.Skip(3), tile => Assert.True(tile.IsGuess));       // nobody outside the group
        Assert.Same(tiles[3], verify.Current);                              // on to what comes after the group
        Assert.Single((await api.GetFromJsonAsync<List<PersonDto>>("/persons"))!);
        Assert.Equal(["face", "person"], (await FactsAsync(api, tiles[0].Asset.Id)).Select(f => f.Kind).Order());
        Assert.Equal(["face", "person"], (await FactsAsync(api, tiles[1].Asset.Id)).Select(f => f.Kind).Order());
        await UntilAsync(() => verify.CurrentPicture!.IsCompleted && tiles.All(tile => tile.Crop.IsCompleted), "the pictures");
        Screenshot(window, "verify-groups");

        // PgUp goes back to the start of the group before; one undo takes the whole group's names back.
        window.KeyPressQwerty(PhysicalKey.PageUp, RawInputModifiers.None);
        Assert.Same(tiles[0], verify.Current);
        window.KeyPressQwerty(PhysicalKey.PageDown, RawInputModifiers.None);
        Assert.Same(tiles[3], verify.Current);
        // A stranger looks like nobody: the known names are offered, but not as a guess.
        await UntilAsync(() => verify.Suggestions.Count == 1, "the names on offer");
        Assert.Equal(("1  Maa", false), (verify.Suggestions[0].Text, verify.Suggestions[0].IsGuess));
        await verify.UndoCommand.ExecuteAsync(null);
        Assert.All(tiles.Take(2), tile => Assert.True(tile.IsGuess && tile.Person is null));
        Assert.Empty(await FactsAsync(api, tiles[0].Asset.Id));
        Assert.Empty(await FactsAsync(api, tiles[2].Asset.Id));             // "not Maa" went with the same undo

        // ---- "Who is this?": one face named, the next one of the same person is offered that name; 1 takes it ----
        tiles[0].SelectCommand.Execute(null);
        verify.NameText = "Maa";
        await verify.NameCommand.ExecuteAsync(null);
        Assert.Same(tiles[1], verify.Current);
        await UntilAsync(() => verify.Suggestions.FirstOrDefault()?.IsGuess == true, "the guess who it is");
        Assert.Equal("1  Maa  0.00", verify.Suggestions[0].Text);
        window.KeyPressQwerty(PhysicalKey.Digit1, RawInputModifiers.None);
        await UntilAsync(() => tiles[1].Person is not null, "the name taken with a number");
        Assert.Equal(("Maa", true), (tiles[1].Caption, tiles[1].IsFace));
        window.Close();
    }

    [AvaloniaFact]
    public async Task Ask_about_one_name_and_answer_face_by_face_and_pick_a_known_name_from_the_list()
    {
        await using var app = await MosaicApp.StartAsync(postgres);
        await app.ScanAsync();
        var api = app.CreateClient();
        await RunAsync(api, alike: true);
        var client = new MosaicClient(app.CreateClient(), "the test server", "boo");
        var main = new MainWindowViewModel(client, new PictureCache(client, Fixtures.NewTempFolder("desktop-cache")));
        var window = new MainWindow { DataContext = main };
        window.Show();
        await UntilAsync(() => main.IsConnected, "the connection");
        main.OpenCommand.Execute(main.Places.Single(place => place.Name == "Verify"));
        var verify = main.Verify;
        await UntilAsync(() => verify.Rows.Count > 0, "the faces");
        window.KeyPressQwerty(PhysicalKey.G, RawInputModifiers.None);
        await UntilAsync(() => verify.Groupings.Count == 1 && verify.Rows.SelectMany(row => row.Tiles).Any(tile => tile.Group is not null) && !verify.IsLoading, "the groups");
        var tiles = verify.Rows.SelectMany(row => row.Tiles).ToList();
        Assert.Equal([0, 0, 0, null, null, null], tiles.Select(tile => tile.Group));
        Assert.Equal(("Face (Y)", "Not a face (N)"), (verify.YesLabel, verify.NoLabel));

        // ---- Q, a name, Enter: the name is asked about. Nothing is written by that. ----
        window.KeyPressQwerty(PhysicalKey.Q, RawInputModifiers.None);
        Assert.True(verify.ChoosingAsked);
        window.KeyTextInput("Maa");
        await UntilAsync(() => verify.NameText == "Maa", "the typed name");
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        await UntilAsync(() => verify.IsAsking, "the name asked about");
        Assert.StartsWith("Is this Maa?", verify.AskText);
        Assert.Equal(("Yes, Maa (Y)", "Not Maa (N)", false, ""), (verify.YesLabel, verify.NoLabel, verify.ChoosingAsked, verify.NameText));
        Assert.Same(tiles[0], verify.Current);
        Assert.Empty(await FactsAsync(api, tiles[0].Asset.Id));

        // ---- Y: it is they. N: it is not they (and nothing is said about it being a face). ----
        window.KeyPressQwerty(PhysicalKey.Y, RawInputModifiers.None);
        await UntilAsync(() => tiles[0].Person is not null && ReferenceEquals(verify.Current, tiles[1]), "yes, they");
        Assert.Equal(("Maa", true), (tiles[0].Caption, tiles[0].IsFace));
        window.KeyPressQwerty(PhysicalKey.N, RawInputModifiers.None);
        await UntilAsync(() => tiles[1].NotPersons.Count == 1 && ReferenceEquals(verify.Current, tiles[2]), "not they");
        Assert.Equal(("not Maa", true), (tiles[1].Caption, tiles[1].IsGuess));
        var not = (await FactsAsync(api, tiles[1].Asset.Id)).Single();
        Assert.Equal(("person", "no", "Maa"), (not.Kind, not.Answer, not.Person!.Name));

        // ---- Space: later. It is the only one left, so it stays the one in question. F: not a face. ----
        window.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None);
        Assert.Same(tiles[2], verify.Current);
        Assert.Null(verify.AskNote);
        window.KeyPressQwerty(PhysicalKey.F, RawInputModifiers.None);
        await UntilAsync(() => tiles[2].IsNotFace, "not a face");
        Assert.Same(tiles[2], verify.Current);                              // the question never leaves its group
        Assert.Equal("Every face of this group has its answer. PgDn: the next group.", verify.AskNote);
        Assert.EndsWith(verify.AskNote!, verify.AskText);

        // ---- U takes that back; Shift+Y: all the rest of the group is they. The one that is not stays out. ----
        window.KeyPressQwerty(PhysicalKey.U, RawInputModifiers.None);
        await UntilAsync(() => tiles[2].IsGuess, "the undo");
        window.KeyPressQwerty(PhysicalKey.Y, RawInputModifiers.Shift);
        await UntilAsync(() => tiles[2].Person is not null, "the rest of the group");
        Assert.Equal(["Maa", "not Maa", "Maa"], tiles.Take(3).Select(tile => tile.Caption));
        Assert.Null(tiles[1].Person);
        Assert.All(tiles.Skip(3), tile => Assert.True(tile.IsGuess && tile.Person is null && tile.NotPersons.Count == 0));
        Assert.True(verify.IsAsking);
        await UntilAsync(() => verify.CurrentPicture!.IsCompleted && tiles.All(tile => tile.Crop.IsCompleted), "the pictures");
        Screenshot(window, "verify-asking");

        // ---- "Not they" is kept: after loading again it is still there, and that person is not offered for the face ----
        var review = (await api.GetFromJsonAsync<RunReviewDto>($"/runs/{verify.SelectedRun!.Run.Id}/review"))!;
        Assert.Equal("Maa", review.Items.Single(item => item.FindingId == tiles[1].FindingId).NotPersons!.Single().Name);
        Assert.All(review.Items.Where(item => item.FindingId != tiles[1].FindingId), item => Assert.Null(item.NotPersons));
        Assert.DoesNotContain((await api.GetFromJsonAsync<List<WhoDto>>($"/findings/{tiles[1].FindingId}/who?maxDistance=2"))!, who => who.Person.Name == "Maa");
        tiles[1].SelectCommand.Execute(null);                               // (the face one is on always stays in sight)
        verify.ShowIndex = 3;                                               // "No name yet"
        var left = verify.Rows.SelectMany(row => row.Tiles).ToList();
        Assert.Equal(4, left.Count);
        Assert.DoesNotContain(tiles[0], left);
        window.KeyPressQwerty(PhysicalKey.F5, RawInputModifiers.None);
        await UntilAsync(() => verify.Rows.Count > 0 && !left.Contains(verify.Rows[0].Tiles[0])
            && verify.Rows.SelectMany(row => row.Tiles).Count() == 4 && !verify.IsLoading, "the faces loaded again");
        left = [.. verify.Rows.SelectMany(row => row.Tiles)];
        Assert.Equal(("not Maa", 0), (left[0].Caption, left[0].Group));
        Assert.Same(left[0], verify.Current);
        await Task.Delay(200);
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(verify.Suggestions);                                   // nothing typed: the one it is not is not on offer

        // ---- Esc ends the question; another group ends it too ----
        Assert.True(verify.IsAsking);
        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Assert.False(verify.IsAsking);
        left[0].SelectCommand.Execute(null);
        window.KeyPressQwerty(PhysicalKey.Q, RawInputModifiers.None);
        window.KeyTextInput("Maa");
        await UntilAsync(() => verify.NameText == "Maa", "the typed name");
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        await UntilAsync(() => verify.IsAsking, "the name asked about again");
        Assert.Equal("Every face of this group has its answer. PgDn: the next group.", verify.AskNote);
        window.KeyPressQwerty(PhysicalKey.PageDown, RawInputModifiers.None);
        Assert.Same(left[1], verify.Current);
        Assert.False(verify.IsAsking);
        Assert.Single((await api.GetFromJsonAsync<List<PersonDto>>("/persons"))!);

        // ---- The name box lists the known names, the likeliest first; ↓ picks another, Enter takes it ----
        await api.PostAsJsonAsync("/persons", new CreatePersonRequest("Mia"));
        await api.PostAsJsonAsync("/persons", new CreatePersonRequest("Adam"));
        window.KeyPressQwerty(PhysicalKey.F5, RawInputModifiers.None);
        await UntilAsync(() => verify.Rows.Count > 0 && !left.Contains(verify.Rows[0].Tiles[0])
            && verify.Rows.SelectMany(row => row.Tiles).Count() == 4 && !verify.IsLoading, "the faces loaded once more");
        left = [.. verify.Rows.SelectMany(row => row.Tiles)];
        left[1].SelectCommand.Execute(null);                                // a stranger
        // Maa has named faces to compare with, so she comes before the names nothing is known of; none is a guess.
        await UntilAsync(() => verify.Suggestions.Count == 3 && verify.Suggestions[0].Name == "Maa", "the names sorted by likeness");
        Assert.Equal(["1  Maa", "2  Adam", "3  Mia"], verify.Suggestions.Select(s => s.Text));
        Assert.Equal([true, false, false], verify.Suggestions.Select(s => s.Picked));
        window.KeyPressQwerty(PhysicalKey.P, RawInputModifiers.None);
        window.KeyTextInput("m");
        await UntilAsync(() => verify.NameText == "m", "the typed letter");
        Assert.Equal(["1  Maa", "2  Mia", "3  Adam"], verify.Suggestions.Select(s => s.Text));   // what starts with it before what only holds it
        window.KeyPressQwerty(PhysicalKey.ArrowDown, RawInputModifiers.None);
        Assert.Equal([false, true, false], verify.Suggestions.Select(s => s.Picked));
        Assert.Same(left[1], verify.Current);                               // the arrows stay in the name box
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        await UntilAsync(() => left[1].Person is not null, "the picked name");
        Assert.Equal(("Mia", true), (left[1].Caption, left[1].IsFace));
        Assert.Equal(3, (await api.GetFromJsonAsync<List<PersonDto>>("/persons"))!.Count);

        // ---- Checking the names: only one person's faces; X on a wrong one takes the name back ----
        var seen = verify.Rows[0].Tiles[0];
        window.KeyPressQwerty(PhysicalKey.F5, RawInputModifiers.None);
        await UntilAsync(() => verify.Rows.Count > 0 && !ReferenceEquals(verify.Rows[0].Tiles[0], seen) && !verify.IsLoading, "the faces and the people");
        Assert.Equal(["(everyone)", "Maa  (2)", "Mia  (1)"], verify.People.Select(choice => choice.Title));
        verify.SelectedPerson = verify.People[1];
        var hers = verify.Rows.SelectMany(row => row.Tiles).ToList();
        Assert.Equal(["Maa", "Maa"], hers.Select(tile => tile.Caption));
        Assert.Same(hers[0], verify.Current);
        window.KeyPressQwerty(PhysicalKey.X, RawInputModifiers.None);
        await UntilAsync(() => hers[0].TakenOut && hers[0].Person is null, "the wrong name taken back");
        Assert.Equal(("taken out", true), (hers[0].Caption, hers[0].IsFace));   // still a face, only not hers
        Assert.Contains(await FactsAsync(api, hers[0].Asset.Id), fact => fact is { Kind: "person", Answer: "no" } && fact.Person!.Name == "Maa");
        verify.SelectedPerson = verify.People[0];
        Assert.Contains(hers[0], verify.Rows.SelectMany(row => row.Tiles));   // "No name yet" again: it is one of them now

        // ---- Folder by folder: the photos of one occasion side by side; the folder is in the title ----
        verify.ShowIndex = 2;
        verify.OrderIndex = 4;
        var ordered = verify.Rows.SelectMany(row => row.Tiles).ToList();
        Assert.All(ordered, tile => Assert.Equal("faces", tile.Folder));
        Assert.Equal(ordered.OrderBy(tile => tile.Group ?? int.MaxValue).ThenBy(tile => tile.Asset.FileName, StringComparer.OrdinalIgnoreCase).ThenBy(tile => tile.Region.Box![0]), ordered);
        Assert.Contains("faces/" + verify.Current!.Asset.FileName, verify.CurrentTitle);
        window.Close();
    }

    [AvaloniaFact]
    public async Task How_far_a_group_is_the_faces_that_look_like_one_person_and_a_name_for_a_clicked_box()
    {
        await using var app = await MosaicApp.StartAsync(postgres);
        await app.ScanAsync();
        var api = app.CreateClient();
        await RunAsync(api, alike: true);
        var client = new MosaicClient(app.CreateClient(), "the test server", "boo");
        await client.CreatePersonAsync("Zed");                              // a person with no face in this run, as one named on another year
        var main = new MainWindowViewModel(client, new PictureCache(client, Fixtures.NewTempFolder("desktop-cache")));
        var window = new MainWindow { DataContext = main };
        window.Show();
        await UntilAsync(() => main.IsConnected, "the connection");
        main.OpenCommand.Execute(main.Places.Single(place => place.Name == "Verify"));
        var verify = main.Verify;
        await UntilAsync(() => verify.Rows.Count > 0 && !verify.IsLoading, "the faces");
        Assert.False(verify.HasProgress);                                   // no groups yet: nothing to be far in
        window.KeyPressQwerty(PhysicalKey.G, RawInputModifiers.None);
        await UntilAsync(() => verify.Groupings.Count == 1 && verify.Rows.SelectMany(row => row.Tiles).Any(tile => tile.Group is not null) && !verify.IsLoading, "the groups");
        var tiles = verify.Rows.SelectMany(row => row.Tiles).ToList();

        // ---- How far the group is: said in words and as a bar, and plainly when it is done ----
        Assert.Equal(("Group 1: 0 of 3 answered, 0 named, 3 to go.", 3, 0, false), (verify.ProgressText, verify.ProgressTotal, verify.ProgressDone, verify.ProgressComplete));
        verify.NameText = "Maa";
        await verify.NameCommand.ExecuteAsync(null);
        Assert.Equal(("Group 1: 1 of 3 answered, 1 named, 2 to go.", 1), (verify.ProgressText, verify.ProgressDone));
        tiles[3].SelectCommand.Execute(null);
        Assert.False(verify.HasProgress);                                   // a face in no group

        // ---- "Looks like Maa": the faces without a name that look like her, the likeliest first, and the question is on ----
        window.KeyPressQwerty(PhysicalKey.F5, RawInputModifiers.None);
        await UntilAsync(() => verify.Rows.Count > 0 && !tiles.Contains(verify.Rows[0].Tiles[0]) && !verify.IsLoading, "the faces and the people");
        // How many faces wait for each name is counted in the background and shown in the picker.
        await UntilAsync(() => verify.Likes.Count == 3 && verify.Likes[1].Open == 2, "the count of faces that look like her");
        // "Looks like" offers every person, also one with no face in this run; "Named" only those with faces here.
        Assert.Equal(["(nobody)", "Maa  (2 to check)", "Zed  (0 to check)"], verify.Likes.Select(choice => choice.LikeTitle));
        Assert.Equal(["(everyone)", "Maa  (1)"], verify.People.Select(choice => choice.Title));
        verify.LikePerson = verify.Likes[1];
        await UntilAsync(() => verify.IsAsking && verify.Rows.SelectMany(row => row.Tiles).Count() == 2, "the faces that look like her");
        var alike = verify.Rows.SelectMany(row => row.Tiles).ToList();
        Assert.Equal([(0, "≈ 0.00"), (0, "≈ 0.01")], alike.Select(tile => (tile.Group, tile.Caption)));
        Assert.Equal(alike.OrderBy(tile => tile.Likeness), alike);
        Assert.StartsWith("Is this Maa?", verify.AskText);
        Assert.Equal("Looks like Maa: 0 of 2 answered, 0 named, 2 to go.", verify.ProgressText);
        window.KeyPressQwerty(PhysicalKey.Y, RawInputModifiers.None);
        await UntilAsync(() => alike[0].Person is not null && ReferenceEquals(verify.Current, alike[1]), "yes, they");
        window.KeyPressQwerty(PhysicalKey.N, RawInputModifiers.None);
        await UntilAsync(() => alike[1].NotPersons.Count == 1 && verify.ProgressComplete, "not they, and the list is done");
        Assert.Equal("Looks like Maa: 2 of 2 answered, 1 named.   ✔ Done.", verify.ProgressText);
        Assert.Equal("Maa  (0 to check)", verify.Likes[1].LikeTitle);      // the number follows the answers
        Assert.StartsWith("Every face in this list has its answer.", verify.AskNote);
        await UntilAsync(() => verify.CurrentPicture!.IsCompleted && alike.All(tile => tile.Crop.IsCompleted), "the pictures");
        Screenshot(window, "verify-looks-like");
        // Esc: the question is over and the usual list is back.
        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        await UntilAsync(() => !verify.IsAsking && !verify.IsLooking && verify.Rows.SelectMany(row => row.Tiles).Count() == 4, "the usual list again");
        // Asked again, there is nobody left to offer: said in words.
        verify.LikePerson = verify.Likes[1];
        await UntilAsync(() => verify.AskNote?.StartsWith("No face without a name looks like Maa", StringComparison.Ordinal) == true, "nobody left");
        Assert.Empty(verify.Rows);
        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        await UntilAsync(() => !verify.IsLooking && verify.Rows.Count > 0, "the usual list once more");

        // ---- Ctrl+click on a box of the photo: that face, and the name box is open for it ----
        var here = verify.Current!;
        var other = verify.Rows.SelectMany(row => row.Tiles).First(tile => !ReferenceEquals(tile, here) && tile.Asset.Id != here.Asset.Id);
        other.SelectCommand.Execute(null);
        await UntilAsync(() => verify.CurrentPicture is { IsCompleted: true } && verify.CurrentBoxes.Count == 2, "the photo with its two boxes");
        Dispatcher.UIThread.RunJobs();
        var photo = window.GetVisualDescendants().OfType<BoxImage>().Single(image => !image.Fill);
        await UntilAsync(() => photo.Source is not null && photo.Bounds.Width > 0, "the photo on the screen");
        var second = verify.CurrentBoxes.Single(box => !box.Current);
        var at = photo.TranslatePoint(new Point((second.X + second.Width / 2) * photo.Bounds.Width, (second.Y + second.Height / 2) * photo.Bounds.Height), window)!.Value;
        window.MouseDown(at, MouseButton.Left, RawInputModifiers.Control);
        window.MouseUp(at, MouseButton.Left, RawInputModifiers.Control);
        Assert.NotSame(other, verify.Current);
        Assert.Equal(other.Asset.Id, verify.Current!.Asset.Id);
        Assert.IsType<TextBox>(window.FocusManager!.GetFocusedElement());
        window.KeyTextInput("Bogi");
        await UntilAsync(() => verify.NameText == "Bogi", "the typed name");
        var clicked = verify.Current;
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        await UntilAsync(() => clicked.Person?.Person?.Name == "Bogi", "the name of the clicked face");
        Assert.Equal("Bogi", clicked.Caption);

        // ---- A: somebody is in the photo with no face to be seen. A fact about the whole photo; a click takes it back. ----
        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        var photoOf = verify.Current!.Asset.Id;
        Assert.False(verify.HasPresent);
        window.KeyPressQwerty(PhysicalKey.A, RawInputModifiers.None);
        Assert.True(verify.ChoosingPresent);
        window.KeyTextInput("Fanni");
        await UntilAsync(() => verify.NameText == "Fanni", "the typed name");
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        await UntilAsync(() => verify.Present.Count == 1, "the person who is also there");
        Assert.Equal((true, false, ""), (verify.HasPresent, verify.ChoosingPresent, verify.NameText));
        var also = (await FactsAsync(api, photoOf)).Single(fact => fact.Kind == "present");
        Assert.Equal(("yes", "Fanni", null), (also.Answer, also.Person!.Name, also.Region));
        // It belongs to the photo: gone on another photo, back on this one.
        var elsewhere = verify.Rows.SelectMany(row => row.Tiles).First(tile => tile.Asset.Id != photoOf);
        elsewhere.SelectCommand.Execute(null);
        await UntilAsync(() => verify.Present.Count == 0, "another photo");
        verify.Rows.SelectMany(row => row.Tiles).First(tile => tile.Asset.Id == photoOf).SelectCommand.Execute(null);
        await UntilAsync(() => verify.Present.Count == 1, "the photo again");
        await verify.RemovePresentCommand.ExecuteAsync(verify.Present[0]);
        Assert.Empty(verify.Present);
        Assert.DoesNotContain(await FactsAsync(api, photoOf), fact => fact.Kind == "present");
        // Without a person such a fact is refused.
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, (await api.PostAsJsonAsync("/facts", new CreateFactRequest(photoOf, "present", "yes"))).StatusCode);
        window.Close();
    }

    /// <summary>Only on purpose (MOSAIC_SCALE_FACES=100000): how long Verify takes with a big run. Numbers go to data/scale.txt.</summary>
    [AvaloniaFact]
    public async Task Verify_with_a_big_run_in_numbers()
    {
        if (ScaleData.Faces == 0) return;
        await using var app = await MosaicApp.StartAsync(postgres);
        var api = app.CreateClient();
        await api.GetAsync("/health");
        await ScaleData.FillAsync(app.ConnectionString, ScaleData.Faces, Math.Max(20, ScaleData.Faces / 300));
        var http = app.CreateClient();
        http.Timeout = TimeSpan.FromMinutes(10);
        var client = new MosaicClient(http, "the test server", "boo");
        var main = new MainWindowViewModel(client, new PictureCache(client, Fixtures.NewTempFolder("desktop-cache")));
        var window = new MainWindow { DataContext = main };
        window.Show();
        await UntilAsync(() => main.IsConnected, "the connection");
        var lines = new List<string> { $"{DateTime.Now:yyyy-MM-dd HH:mm}  the app, Verify, {ScaleData.Faces} faces" };
        async Task TimedAsync(string what, Func<Task> action)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            await action();
            lines.Add(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"  {watch.Elapsed.TotalSeconds,7:0.00} s  {what}"));
        }
        async Task LongAsync(Func<bool> condition, string what)
        {
            for (var i = 0; i < 12000 && !condition(); i++)
            {
                await Task.Delay(25);
                Dispatcher.UIThread.RunJobs();
            }
            Assert.True(condition(), "Waited 5 minutes for: " + what);
        }
        var verify = main.Verify;
        await TimedAsync("open Verify: every face loaded and laid out", async () =>
        {
            main.OpenCommand.Execute(main.Places.Single(place => place.Name == "Verify"));
            await LongAsync(() => verify.Rows.Count > 0 && !verify.IsLoading, "the faces");
        });
        lines.Add($"           {verify.Summary}");
        await TimedAsync("100 times: to the next face, without keyboard and screen", () =>
        {
            for (var i = 0; i < 100; i++) verify.MoveCommand.Execute("next");
            return Task.CompletedTask;
        });
        await TimedAsync("20 faces answered, without keyboard and screen", async () =>
        {
            for (var i = 0; i < 20; i++) await verify.ConfirmCommand.ExecuteAsync(null);
        });
        await TimedAsync("20 times: one move, then the screen brought up to date", () =>
        {
            for (var i = 0; i < 20; i++)
            {
                verify.MoveCommand.Execute("next");
                Dispatcher.UIThread.RunJobs();
                window.CaptureRenderedFrame();
            }
            return Task.CompletedTask;
        });
        await TimedAsync("100 times: skip to the next face", () =>
        {
            for (var i = 0; i < 100; i++) window.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None);
            return Task.CompletedTask;
        });
        await TimedAsync("20 faces answered with Y", async () =>
        {
            for (var i = 0; i < 20; i++)
            {
                var at = verify.Current!;
                window.KeyPressQwerty(PhysicalKey.Y, RawInputModifiers.None);
                await LongAsync(() => !ReferenceEquals(verify.Current, at), "the next face");
            }
        });
        await TimedAsync("order: largest faces first", () => { verify.OrderIndex = 3; return Task.CompletedTask; });
        await TimedAsync("show: no name yet", () => { verify.ShowIndex = 3; return Task.CompletedTask; });
        await TimedAsync("the counts of faces waiting, for every person", () => LongAsync(() => verify.Likes.Count > 1 && verify.Likes[1].Open is not null, "the counts"));
        await TimedAsync("looks like the first person: asked and listed", async () =>
        {
            verify.LikePerson = verify.Likes[1];
            await LongAsync(() => verify.IsAsking, "the look-alikes");
        });
        lines.Add($"           {verify.ProgressText}");
        await TimedAsync("group (G) and show group by group", async () =>
        {
            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            await LongAsync(() => !verify.IsLooking, "the usual list");
            await verify.GroupCommand.ExecuteAsync(null);
            await LongAsync(() => verify.Groupings.Count == 1 && !verify.IsLoading, "the groups");
        });
        lines.Add($"           {verify.GroupNote}");
        var folder = Path.Combine(Fixtures.RepoRoot(), "data");
        Directory.CreateDirectory(folder);
        await File.AppendAllTextAsync(Path.Combine(folder, "scale.txt"), string.Join('\n', lines) + "\n\n");
        window.Close();
    }

    [AvaloniaFact]
    public async Task Every_screen_lists_what_can_be_done_on_it_at_the_bottom()
    {
        await using var app = await MosaicApp.StartAsync(postgres);
        var client = new MosaicClient(app.CreateClient(), "the test server", "boo");
        var main = new MainWindowViewModel(client, new PictureCache(client, Fixtures.NewTempFolder("desktop-cache")));
        var window = new MainWindow { DataContext = main };
        window.Show();
        await UntilAsync(() => main.IsConnected, "the connection");
        foreach (var place in main.Places)
        {
            main.OpenCommand.Execute(place);
            Assert.NotEmpty(main.Current.Tips);
            Dispatcher.UIThread.RunJobs();
            // They are really on the screen, not only in the view model.
            var shown = window.GetVisualDescendants().OfType<TextBlock>().Select(text => text.Text).ToHashSet();
            Assert.All(main.Current.Tips, tip => Assert.Contains(tip.Keys, shown));
        }
        // ---- The Guide: tasks on the left, the steps of the picked one on the right, from docs/guide.md ----
        Assert.Same(main.Guide, main.Current);                              // the last place opened above
        Assert.Contains(main.Guide.Topics, topic => topic.Title == "Group faces and name people");
        Assert.All(main.Guide.Topics, topic => Assert.NotEmpty(topic.Lines));
        main.Guide.SelectedTopic = main.Guide.Topics.Single(topic => topic.Title == "Group faces and name people");
        Dispatcher.UIThread.RunJobs();
        Assert.Contains(main.Guide.SelectedTopic.Lines, line => line.IsStep && line.Parts.Any(part => part is { IsKey: true, Text: "Shift+Enter" }));
        Screenshot(window, "guide");

        // Every key the Verify place answers to is among its tips.
        var keys = string.Join(" ", main.Verify.Tips.Select(tip => tip.Keys));
        Assert.All(new[] { "Y", "N", "I", "Shift+N", "Shift+I", "Space", "U", "P", "O", "G", "X", "PgDn", "Shift+Enter", "1 … 9", "Slider", "F5", "Drag", "Click" }, key => Assert.Contains(key, keys));
        Screenshot(window, "tips");
        window.Close();
    }

    [Fact]
    public void A_click_on_the_photo_means_the_smallest_box_under_it()
    {
        var picture = new Rect(0, 0, 100, 100);
        BoxMark large = new(0.1, 0.1, 0.6, 0.6), small = new(0.2, 0.2, 0.1, 0.1);
        Assert.Same(small, PictureFit.Picked([large, small], new Point(25, 25), picture));
        Assert.Same(large, PictureFit.Picked([large, small], new Point(60, 60), picture));
        Assert.Null(PictureFit.Picked([large, small], new Point(90, 90), picture));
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

    [Fact]
    public void A_zoomed_photo_is_placed_by_its_middle_and_never_leaves_its_frame()
    {
        var fit = new Rect(25, 0, 50, 100);       // a tall picture in a square control
        var control = new Size(100, 100);
        Assert.Equal(fit, PictureFit.Zoomed(fit, control, 1, new Point(0.2, 0.2)));
        // Twice as large, around its middle: it now fills the control from side to side.
        Assert.Equal(new Rect(0, -50, 100, 200), PictureFit.Zoomed(fit, control, 2, new Point(0.5, 0.5)));
        // Asked for a corner: moved as far as it goes, the edge stays at the edge of the fitted place.
        Assert.Equal(new Rect(25, 0, 100, 200), PictureFit.Zoomed(fit, control, 2, new Point(0, 0)));
        Assert.Equal(new Rect(-25, -100, 100, 200), PictureFit.Zoomed(fit, control, 2, new Point(1, 1)));
        Assert.Equal(new Point(0.5, 0.5), PictureFit.MiddleOf(new Rect(0, -50, 100, 200), control));
        // Close-up: a small face takes about a third of the picture; a large one leaves the picture whole.
        var (zoom, middle) = PictureFit.CloseUp(new BoxMark(0.4, 0.2, 0.033, 0.02), BoxImage.MaxZoom);
        Assert.Equal((10.0, 0.4165, 0.21), (Math.Round(zoom, 3), Math.Round(middle.X, 4), Math.Round(middle.Y, 4)));
        Assert.Equal(1, PictureFit.CloseUp(new BoxMark(0.1, 0.1, 0.5, 0.6), BoxImage.MaxZoom).Zoom);
        Assert.Equal(BoxImage.MaxZoom, PictureFit.CloseUp(new BoxMark(0.1, 0.1, 0.01, 0.01), BoxImage.MaxZoom).Zoom);
    }

    [Fact]
    public void Lighten_stretches_a_dark_picture_over_the_whole_range_and_lifts_its_middle()
    {
        // A dark photo: everything between 5 and 60, most of it very dark.
        var dark = new long[256];
        for (var i = 5; i <= 60; i++) dark[i] = i < 20 ? 1000 : 100;
        var curve = Levels.Curve(dark);
        Assert.Equal((0, 255), (curve[5], curve[60]));
        Assert.True(curve[12] > 100, $"the middle of a dark picture is lifted to a mid grey, not {curve[12]}");
        Assert.Equal(curve.Order(), curve);                                 // never turns light and dark around
        // One flat colour: left alone.
        var flat = new long[256];
        flat[80] = 5000;
        Assert.Equal(Enumerable.Range(0, 256).Select(i => (byte)i), Levels.Curve(flat));
        // A picture that already uses the whole range evenly: nearly unchanged.
        var even = Enumerable.Repeat(100L, 256).ToArray();
        Assert.All(Enumerable.Range(0, 256), i => Assert.InRange(Levels.Curve(even)[i] - i, -12, 12));
    }

    [AvaloniaFact]
    public async Task The_large_photo_zooms_moves_lightens_and_goes_close_up_to_the_face()
    {
        await using var app = await MosaicApp.StartAsync(postgres);
        await app.ScanAsync();
        var api = app.CreateClient();
        await RunAsync(api, tiny: true);
        var client = new MosaicClient(app.CreateClient(), "the test server", "boo");
        var main = new MainWindowViewModel(client, new PictureCache(client, Fixtures.NewTempFolder("desktop-cache")));
        var window = new MainWindow { DataContext = main };
        window.Show();
        await UntilAsync(() => main.IsConnected, "the connection");
        main.OpenCommand.Execute(main.Places.Single(place => place.Name == "Verify"));
        var verify = main.Verify;
        await UntilAsync(() => verify.Rows.Count > 0 && !verify.IsLoading && verify.CurrentPicture is { IsCompleted: true }, "the faces and the photo");
        Dispatcher.UIThread.RunJobs();
        var photo = window.GetVisualDescendants().OfType<BoxImage>().Single(image => !image.Fill);
        await UntilAsync(() => photo.Source is not null && photo.Bounds.Width > 0, "the photo on the screen");
        Assert.Equal((1, new Point(0.5, 0.5)), (photo.Zoom, photo.Middle));

        // ---- The wheel zooms at the pointer; the right button moves; a right double click shows the whole again ----
        var corner = photo.TranslatePoint(new Point(photo.Bounds.Width * 0.25, photo.Bounds.Height * 0.25), window)!.Value;
        window.MouseWheel(corner, new Vector(0, 3), RawInputModifiers.None);
        Assert.Equal(1.953, Math.Round(photo.Zoom, 3));
        Assert.True(photo.Middle.X < 0.5 && photo.Middle.Y < 0.5, "zoomed towards the pointer, up and left");
        var before = photo.Middle;
        window.MouseDown(corner, MouseButton.Right, RawInputModifiers.None);
        window.MouseMove(corner + new Vector(-20, -10), RawInputModifiers.RightMouseButton);
        window.MouseUp(corner + new Vector(-20, -10), MouseButton.Right, RawInputModifiers.None);
        Assert.True(photo.Middle.X > before.X && photo.Middle.Y > before.Y, "dragged left and up: what is right and below comes in");
        Assert.Empty(await FactsAsync(api, verify.Current!.Asset.Id));     // the right button draws no face
        for (var i = 0; i < 20; i++) window.MouseWheel(corner, new Vector(0, 3), RawInputModifiers.None);
        Assert.Equal(BoxImage.MaxZoom, photo.Zoom);
        window.MouseWheel(corner, new Vector(0, -40), RawInputModifiers.None);
        Assert.Equal(1, photo.Zoom);

        // ---- C: close-up. The photo goes to the face in question by itself, face after face. ----
        var small = verify.Rows.SelectMany(row => row.Tiles).First(tile => tile.Size < 0.05);
        small.SelectCommand.Execute(null);
        window.KeyPressQwerty(PhysicalKey.C, RawInputModifiers.None);
        Assert.True(main.Look.CloseUp);
        await UntilAsync(() => photo.Zoom > 5, "the close-up of a small face");
        Assert.Equal((0.065, 0.065), (Math.Round(photo.Middle.X, 3), Math.Round(photo.Middle.Y, 3)));
        var large = verify.Rows.SelectMany(row => row.Tiles).First(tile => tile.Size > 0.2);
        large.SelectCommand.Execute(null);
        await UntilAsync(() => photo.Zoom < 2, "the close-up of a large face");
        window.KeyPressQwerty(PhysicalKey.C, RawInputModifiers.None);
        Assert.Equal((false, 1), (main.Look.CloseUp, photo.Zoom));

        // ---- L: lighten, the photo and the small pictures of the faces; only on screen ----
        window.KeyPressQwerty(PhysicalKey.L, RawInputModifiers.None);
        Assert.True(main.Look.Lighten);
        Assert.All(window.GetVisualDescendants().OfType<BoxImage>(), image => Assert.True(image.Lighten));
        Assert.NotNull(Levels.Lighten(photo.Source!));
        await UntilAsync(() => verify.Rows.SelectMany(row => row.Tiles).All(tile => tile.Crop.IsCompleted), "the pictures");
        Screenshot(window, "verify-lightened");
        // While a name is typed, the letters are letters.
        window.KeyPressQwerty(PhysicalKey.P, RawInputModifiers.None);
        window.KeyPressQwerty(PhysicalKey.L, RawInputModifiers.None);
        window.KeyPressQwerty(PhysicalKey.C, RawInputModifiers.None);
        Assert.Equal((true, false), (main.Look.Lighten, main.Look.CloseUp));
        Assert.All(new[] { "Mouse wheel", "Right button drag", "L", "C" }, key => Assert.Contains(verify.Tips, tip => tip.Keys.StartsWith(key, StringComparison.Ordinal)));
        window.Close();
    }
}
