using System.Net;
using System.Net.Http.Json;
using Mosaic.Contracts;
using Mosaic.TestKit;

namespace Mosaic.Server.Tests;

public class ReviewTests(PostgresFixture postgres)
{
    private static readonly double[] Left = [0.10, 0.10, 0.20, 0.20];
    private static readonly double[] Right = [0.60, 0.10, 0.20, 0.20];
    private static readonly double[] Below = [0.40, 0.60, 0.10, 0.10];

    /// <summary>A finished run on the faces sample that found Left and Right in every picture.</summary>
    private static async Task<RunDto> RunAsync(HttpClient client)
    {
        await client.PostAsJsonAsync("/runners/hello", new RunnerHelloRequest("r", [new ToolInfo("facefinder", "1", ["photo"], ["face"])]));
        var sample = await (await client.PostAsJsonAsync("/samples", new CreateSampleRequest("faces", "fixtures", "faces"))).Content.ReadFromJsonAsync<SampleDto>();
        var run = await (await client.PostAsJsonAsync("/runs", new CreateRunRequest("facefinder", sample!.Id))).Content.ReadFromJsonAsync<RunDto>();
        var items = await (await client.PostAsJsonAsync("/work/lease", new LeaseRequest("r", 10))).Content.ReadFromJsonAsync<List<WorkItem>>();
        foreach (var item in items!)
            await client.PostAsJsonAsync("/work/result", new WorkResult("r", item.RunId, item.AssetId, true,
                [new FindingDto("face", new RegionDto(Left), 0.9), new FindingDto("face", new RegionDto(Right), 0.55)]));
        return run!;
    }

    private static async Task<FactDto> AddAsync(HttpClient client, CreateFactRequest request)
    {
        var response = await client.PostAsJsonAsync("/facts", request);
        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<FactDto>())!;
    }

    [Fact]
    public async Task The_review_of_a_run_shows_each_finding_with_what_a_person_said_and_what_the_run_missed()
    {
        await using var app = await MosaicApp.StartAsync(postgres);
        await app.ScanAsync("faces");
        var client = app.CreateClient();
        var run = await RunAsync(client);

        var before = (await client.GetFromJsonAsync<RunReviewDto>($"/runs/{run.Id}/review"))!;
        Assert.Equal(("face", 6), (before.Kind, before.Items.Count));
        Assert.All(before.Items, item => Assert.True(item is { FindingId: not null, Judgement: null, Person: null }));

        var lisa = before.Items.Where(item => item.Asset.FileName == "mona-lisa.jpg").ToList();
        var (left, right) = (lisa.Single(i => i.Score > 0.8), lisa.Single(i => i.Score < 0.8));
        var asset = left.Asset.Id;
        var person = await (await client.PostAsJsonAsync("/persons", new CreatePersonRequest("Lisa"))).Content.ReadFromJsonAsync<PersonDto>();

        await AddAsync(client, new CreateFactRequest(asset, "face", "yes", FromFinding: left.FindingId, By: "boo"));
        await AddAsync(client, new CreateFactRequest(asset, "person", "yes", FromFinding: left.FindingId, PersonId: person!.Id, By: "boo"));
        var no = await AddAsync(client, new CreateFactRequest(asset, "face", "no", FromFinding: right.FindingId, By: "boo"));
        await AddAsync(client, new CreateFactRequest(asset, "face", "yes", new RegionDto(Below), By: "boo"));   // drawn by hand

        var after = (await client.GetFromJsonAsync<RunReviewDto>($"/runs/{run.Id}/review"))!;
        var now = after.Items.Where(item => item.Asset.Id == asset).ToList();
        Assert.Equal(3, now.Count);
        var confirmed = now.Single(item => item.FindingId == left.FindingId);
        Assert.Equal(("yes", "Lisa"), (confirmed.Judgement!.Answer, confirmed.Person!.Person!.Name));
        var rejected = now.Single(item => item.FindingId == right.FindingId);
        Assert.Equal(("no", null), (rejected.Judgement!.Answer, rejected.Person));
        var missed = now.Single(item => item.FindingId is null);
        Assert.Equal(Below, missed.Region.Box);
        Assert.Equal(("yes", null), (missed.Judgement!.Answer, missed.Score));
        // The other pictures are untouched.
        Assert.Equal(4, after.Items.Count(item => item.Asset.Id != asset && item.Judgement is null));

        // An undo makes the place unjudged again.
        await client.PostAsync($"/facts/{no.Id}/withdraw?by=boo", null);
        var undone = (await client.GetFromJsonAsync<RunReviewDto>($"/runs/{run.Id}/review"))!;
        Assert.Null(undone.Items.Single(item => item.FindingId == right.FindingId).Judgement);

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/runs/999999/review")).StatusCode);
    }

    [Fact]
    public async Task A_run_is_scored_against_the_facts_whoever_found_the_faces_first()
    {
        await using var app = await MosaicApp.StartAsync(postgres);
        await app.ScanAsync("faces");
        var client = app.CreateClient();
        var run = await RunAsync(client);

        var nothingYet = (await client.GetFromJsonAsync<RunScoreDto>($"/runs/{run.Id}/score"))!;
        Assert.Equal((0, 0, 0, 0, 6), (nothingYet.JudgedAssets, nothingYet.Right, nothingYet.Wrong, nothingYet.Missed, nothingYet.NotJudged));
        Assert.Equal((null, null), (nothingYet.Precision, nothingYet.Recall));
        Assert.Empty(nothingYet.Assets);

        // In one picture a person says: Left is a face (drawn a little differently than the tool did),
        // Right is not one, and there is a face below that the tool did not find.
        var asset = (await client.GetFromJsonAsync<RunReviewDto>($"/runs/{run.Id}/review"))!.Items.First(i => i.Asset.FileName == "mona-lisa.jpg").Asset.Id;
        await AddAsync(client, new CreateFactRequest(asset, "face", "yes", new RegionDto([0.11, 0.10, 0.20, 0.22]), By: "boo"));
        await AddAsync(client, new CreateFactRequest(asset, "face", "no", new RegionDto(Right), By: "boo"));
        await AddAsync(client, new CreateFactRequest(asset, "face", "yes", new RegionDto(Below), By: "boo"));

        var score = (await client.GetFromJsonAsync<RunScoreDto>($"/runs/{run.Id}/score"))!;
        Assert.Equal((1, 1, 1, 1, 4), (score.JudgedAssets, score.Right, score.Wrong, score.Missed, score.NotJudged));
        Assert.Equal((0.5, 0.5), (score.Precision, score.Recall));
        var judged = score.Assets.Single();
        Assert.Equal("mona-lisa.jpg", judged.Asset.FileName);
        Assert.Equal([ScoredAs.Missed, ScoredAs.Right, ScoredAs.Wrong], judged.Boxes.Select(b => b.As).Order());
        Assert.Equal(Below, judged.Boxes.Single(b => b.As == ScoredAs.Missed).Region.Box);

        // The run can be deleted; the facts stay and score the next run.
        await client.DeleteAsync($"/runs/{run.Id}");
        Assert.Equal(3, (await client.GetFromJsonAsync<List<FactDto>>($"/assets/{asset}/facts"))!.Count);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/runs/{run.Id}/score")).StatusCode);
    }

    [Fact]
    public async Task The_views_show_facts_first_and_the_guesses_of_the_run_they_use()
    {
        await using var app = await MosaicApp.StartAsync(postgres);
        await app.ScanAsync("faces");
        var client = app.CreateClient();
        var run = await RunAsync(client);
        var review = (await client.GetFromJsonAsync<RunReviewDto>($"/runs/{run.Id}/review"))!;
        var judged = review.Items[0].Asset.Id;
        var left = review.Items.Single(i => i.Asset.Id == judged && i.Region.Box![0] < 0.5);
        var right = review.Items.Single(i => i.Asset.Id == judged && i.Region.Box![0] > 0.5);
        var other = review.Items.First(i => i.Asset.Id != judged).Asset.Id;
        var person = await (await client.PostAsJsonAsync("/persons", new CreatePersonRequest("Lisa"))).Content.ReadFromJsonAsync<PersonDto>();
        await AddAsync(client, new CreateFactRequest(judged, "face", "yes", FromFinding: left.FindingId, By: "boo"));
        await AddAsync(client, new CreateFactRequest(judged, "person", "yes", FromFinding: left.FindingId, PersonId: person!.Id, By: "boo"));
        await AddAsync(client, new CreateFactRequest(judged, "face", "no", FromFinding: right.FindingId, By: "boo"));

        // No run is used in the views yet: only what a person confirmed is seen.
        var seen = (await client.GetFromJsonAsync<List<ReviewItemDto>>($"/assets/{judged}/seen"))!;
        Assert.Equal("Lisa", seen.Single().Person!.Person!.Name);
        Assert.Empty((await client.GetFromJsonAsync<List<ReviewItemDto>>($"/assets/{other}/seen"))!);

        // The run is the one the views use: its guesses fill in where nothing is said; what was rejected stays out.
        var promoted = await (await client.PostAsync($"/runs/{run.Id}/promote", null)).Content.ReadFromJsonAsync<RunDto>();
        Assert.Equal(RunKind.Promoted, promoted!.Kind);
        Assert.Equal("Lisa", (await client.GetFromJsonAsync<List<ReviewItemDto>>($"/assets/{judged}/seen"))!.Single().Person!.Person!.Name);
        var guesses = (await client.GetFromJsonAsync<List<ReviewItemDto>>($"/assets/{other}/seen"))!;
        Assert.Equal(2, guesses.Count);
        Assert.All(guesses, item => Assert.Null(item.Judgement));

        // It cannot be deleted while it is used; a grouping cannot be used; taking it back makes it an experiment again.
        Assert.Equal(HttpStatusCode.Conflict, (await client.DeleteAsync($"/runs/{run.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync("/runs/999999/promote", null)).StatusCode);
        var demoted = await (await client.PostAsync($"/runs/{run.Id}/demote", null)).Content.ReadFromJsonAsync<RunDto>();
        Assert.Equal(RunKind.Experiment, demoted!.Kind);
        Assert.Empty((await client.GetFromJsonAsync<List<ReviewItemDto>>($"/assets/{other}/seen"))!);
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/runs/{run.Id}")).StatusCode);
        Assert.Equal("Lisa", (await client.GetFromJsonAsync<List<ReviewItemDto>>($"/assets/{judged}/seen"))!.Single().Person!.Person!.Name);   // facts outlive the run
    }

    [Fact]
    public async Task A_crop_is_a_small_square_around_the_box_made_once()
    {
        await using var app = await MosaicApp.StartAsync(postgres);
        await app.ScanAsync("faces");
        var client = app.CreateClient();
        var run = await RunAsync(client);
        var asset = (await client.GetFromJsonAsync<RunReviewDto>($"/runs/{run.Id}/review"))!.Items[0].Asset.Id;

        var bytes = await client.GetByteArrayAsync($"/assets/{asset}/crop?box=0.35,0.14,0.25,0.21");
        using (var image = NetVips.Image.NewFromBuffer(bytes))
            Assert.Equal((192, 192), (image.Width, image.Height));
        await client.GetByteArrayAsync($"/assets/{asset}/crop?box=0.35,0.14,0.25,0.21");
        Assert.Single(Directory.GetFiles(Path.Combine(app.DerivedDir, "images", "crops"), "*", SearchOption.AllDirectories));

        // A box at the very edge still gives a whole square.
        using (var edge = NetVips.Image.NewFromBuffer(await client.GetByteArrayAsync($"/assets/{asset}/crop?box=0.9,0.9,0.1,0.1")))
            Assert.Equal((192, 192), (edge.Width, edge.Height));

        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync($"/assets/{asset}/crop?box=0.9,0.9,0.5,0.5")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync($"/assets/{asset}/crop")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/assets/999999/crop?box=0.1,0.1,0.2,0.2")).StatusCode);
    }
}
