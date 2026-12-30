using System.Net;
using System.Net.Http.Json;
using Mosaic.Contracts;
using Mosaic.TestKit;

namespace Mosaic.Server.Tests;

public class CompareTests(PostgresFixture postgres)
{
    private static readonly double[] Left = [0.10, 0.10, 0.20, 0.20];
    private static readonly double[] LeftDrawnLarger = [0.09, 0.08, 0.22, 0.24];
    private static readonly double[] Right = [0.60, 0.10, 0.20, 0.20];
    private static readonly double[] Below = [0.40, 0.60, 0.10, 0.10];

    /// <summary>A run of a tool on the faces sample, finished through the API the way a worker would, with the
    /// boxes <paramref name="boxes"/> gives per file name. A file name that gives null is left undone.</summary>
    private static async Task<RunDto> RunAsync(HttpClient client, MosaicApp app, long sampleId, string tool, Func<string, double[][]?> boxes)
    {
        await client.PostAsJsonAsync("/runners/hello", new RunnerHelloRequest("r-" + tool, [new ToolInfo(tool, "1", ["photo"], ["face"])]));
        var run = await (await client.PostAsJsonAsync("/runs", new CreateRunRequest(tool, sampleId))).Content.ReadFromJsonAsync<RunDto>();
        var items = await (await client.PostAsJsonAsync("/work/lease", new LeaseRequest("r-" + tool, 10))).Content.ReadFromJsonAsync<List<WorkItem>>();
        foreach (var item in items!)
        {
            var name = (await client.GetFromJsonAsync<AssetDetailDto>($"/assets/{item.AssetId}"))!.Asset.FileName;
            if (boxes(name) is not { } found) continue;
            var stored = await client.PostAsJsonAsync("/work/result", new WorkResult("r-" + tool, item.RunId, item.AssetId, true,
                [.. found.Select((box, i) => new FindingDto("face", new RegionDto(box), 0.9 - i * 0.1))]));
            Assert.Equal(HttpStatusCode.NoContent, stored.StatusCode);
        }
        return run!;
    }

    [Fact]
    public async Task Two_runs_are_compared_box_by_box_on_the_files_both_finished()
    {
        await using var app = await MosaicApp.StartAsync(postgres);
        await app.ScanAsync("faces");
        var client = app.CreateClient();
        var sample = await (await client.PostAsJsonAsync("/samples", new CreateSampleRequest("faces", "fixtures", "faces"))).Content.ReadFromJsonAsync<SampleDto>();

        var one = await RunAsync(client, app, sample!.Id, "one", name => name switch
        {
            "mona-lisa.jpg" => [Left, Right],      // the other tool draws Left larger and misses Right
            "night-watch.jpg" => [Left],           // both find the same, exactly
            _ => [],                               // nothing here; the other tool finds one
        });
        var two = await RunAsync(client, app, sample.Id, "two", name => name switch
        {
            "mona-lisa.jpg" => [LeftDrawnLarger],
            "night-watch.jpg" => [Left],
            _ => [Below],
        });

        var result = (await client.GetFromJsonAsync<RunComparisonDto>($"/runs/{one.Id}/compare/{two.Id}"))!;

        Assert.Equal(("one", "two", "face", 0.4), (result.First.Tool, result.Second.Tool, result.Kind, result.MinOverlap));
        Assert.Equal((3, 2), (result.Compared, result.Differing));
        Assert.Equal((2, 1, 1), (result.Both, result.OnlyFirst, result.OnlySecond));
        Assert.InRange(result.AverageOverlap!.Value, 0.85, 0.9);   // one pair exact, one drawn larger (about 0.76)

        var byName = result.Assets.ToDictionary(a => a.Asset.FileName);
        var lisa = byName["mona-lisa.jpg"];
        Assert.Equal((1, 1, 0), (lisa.Both, lisa.OnlyFirst, lisa.OnlySecond));
        var pair = lisa.Boxes.Single(b => b.Side == ComparedSide.Both);
        Assert.Equal(Left, pair.Region.Box);
        Assert.Equal(LeftDrawnLarger, pair.RegionSecond!.Box);
        Assert.Equal((0.9, 0.9), (Math.Round(pair.ScoreFirst!.Value, 3), Math.Round(pair.ScoreSecond!.Value, 3)));
        Assert.InRange(pair.Overlap!.Value, 0.7, 0.8);
        var alone = lisa.Boxes.Single(b => b.Side == ComparedSide.First);
        Assert.Equal(Right, alone.Region.Box);
        Assert.Equal((0.8, null), (Math.Round(alone.ScoreFirst!.Value, 3), alone.ScoreSecond));
        Assert.Equal(1.0, byName["night-watch.jpg"].Boxes.Single().Overlap);
        Assert.Equal(ComparedSide.Second, byName["pearl-earring.jpg"].Boxes.Single().Side);

        // Turned around, the sides swap and the numbers stay.
        var back = (await client.GetFromJsonAsync<RunComparisonDto>($"/runs/{two.Id}/compare/{one.Id}"))!;
        Assert.Equal((2, 1, 1, result.AverageOverlap), (back.Both, back.OnlyFirst, back.OnlySecond, back.AverageOverlap));

        // With a higher bar the larger-drawn box is no longer the same face.
        var strict = (await client.GetFromJsonAsync<RunComparisonDto>($"/runs/{one.Id}/compare/{two.Id}?minOverlap=0.8"))!;
        Assert.Equal((1, 2, 2), (strict.Both, strict.OnlyFirst, strict.OnlySecond));
    }

    [Fact]
    public async Task A_file_one_run_has_not_finished_is_left_out_and_bad_requests_are_refused()
    {
        await using var app = await MosaicApp.StartAsync(postgres);
        await app.ScanAsync("faces");
        var client = app.CreateClient();
        var sample = await (await client.PostAsJsonAsync("/samples", new CreateSampleRequest("faces", "fixtures", "faces"))).Content.ReadFromJsonAsync<SampleDto>();
        var one = await RunAsync(client, app, sample!.Id, "one", _ => [Left]);
        var two = await RunAsync(client, app, sample.Id, "two", name => name == "mona-lisa.jpg" ? null : [Left]);

        var result = (await client.GetFromJsonAsync<RunComparisonDto>($"/runs/{one.Id}/compare/{two.Id}"))!;
        Assert.Equal((2, 0, 2), (result.Compared, result.Differing, result.Both));
        Assert.DoesNotContain(result.Assets, a => a.Asset.FileName == "mona-lisa.jpg");

        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync($"/runs/{one.Id}/compare/{one.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync($"/runs/{one.Id}/compare/{two.Id}?minOverlap=0")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/runs/{one.Id}/compare/999999")).StatusCode);
    }

    [Fact]
    public async Task The_differences_of_two_runs_are_judged_and_an_ignored_place_counts_for_nothing()
    {
        await using var app = await MosaicApp.StartAsync(postgres);
        await app.ScanAsync("faces");
        var client = app.CreateClient();
        var sample = await (await client.PostAsJsonAsync("/samples", new CreateSampleRequest("faces", "fixtures", "faces"))).Content.ReadFromJsonAsync<SampleDto>();
        var one = await RunAsync(client, app, sample!.Id, "one", name => name switch
        {
            "mona-lisa.jpg" => [Left, Right], "night-watch.jpg" => [Left], _ => [],
        });
        var two = await RunAsync(client, app, sample.Id, "two", name => name switch
        {
            "mona-lisa.jpg" => [LeftDrawnLarger], "night-watch.jpg" => [Left], _ => [Below],
        });

        // Every place either run found, once, with who found it.
        var review = (await client.GetFromJsonAsync<RunReviewDto>($"/runs/{one.Id}/compare/{two.Id}/review"))!;
        Assert.Equal(("one", "two"), (review.Run.Tool, review.Second!.Tool));
        Assert.Equal([ComparedSide.Both, ComparedSide.Both, ComparedSide.First, ComparedSide.Second], review.Items.Select(i => i.Side).Order());
        Assert.All(review.Items, item => Assert.Null(item.Judgement));
        var right = review.Items.Single(i => i.Side == ComparedSide.First);
        var below = review.Items.Single(i => i.Side == ComparedSide.Second);
        Assert.Equal(Right, right.Region.Box);
        Assert.Equal(Below, below.Region.Box);
        var open = (await client.GetFromJsonAsync<RunComparisonDto>($"/runs/{one.Id}/compare/{two.Id}"))!;
        Assert.Equal(2, open.Assets.Sum(a => a.Open));

        // A person: what only "two" has is not a face; what only "one" has should not count (say, too small).
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/facts",
            new CreateFactRequest(right.Asset.Id, "face", "maybe", FromFinding: right.FindingId, By: "boo"))).StatusCode);
        Assert.True((await client.PostAsJsonAsync("/facts", new CreateFactRequest(right.Asset.Id, "face", "ignore", FromFinding: right.FindingId, By: "boo"))).IsSuccessStatusCode);
        Assert.True((await client.PostAsJsonAsync("/facts", new CreateFactRequest(below.Asset.Id, "face", "no", FromFinding: below.FindingId, By: "boo"))).IsSuccessStatusCode);

        var judged = (await client.GetFromJsonAsync<RunComparisonDto>($"/runs/{one.Id}/compare/{two.Id}"))!;
        Assert.Equal(0, judged.Assets.Sum(a => a.Open));
        Assert.Equal((2, 1, 1), (judged.Both, judged.OnlyFirst, judged.OnlySecond));   // judging changes nothing in who found what
        Assert.Equal([null, null, "ignore", "no"], judged.Assets.SelectMany(a => a.Boxes).Select(b => b.Answer).Order());
        var again = (await client.GetFromJsonAsync<RunReviewDto>($"/runs/{one.Id}/compare/{two.Id}/review"))!;
        Assert.Equal("ignore", again.Items.Single(i => i.Side == ComparedSide.First).Judgement!.Answer);
        Assert.Equal("no", again.Items.Single(i => i.Side == ComparedSide.Second).Judgement!.Answer);

        // The numbers: "one" is neither rewarded nor punished for the ignored place; "two" was wrong once.
        var scoreOne = (await client.GetFromJsonAsync<RunScoreDto>($"/runs/{one.Id}/score"))!;
        Assert.Equal((0, 0, 0, 1, 2, null), (scoreOne.Right, scoreOne.Wrong, scoreOne.Missed, scoreOne.Ignored, scoreOne.NotJudged, scoreOne.Precision));
        var scoreTwo = (await client.GetFromJsonAsync<RunScoreDto>($"/runs/{two.Id}/score"))!;
        Assert.Equal((0, 1, 0, 0, 2), (scoreTwo.Right, scoreTwo.Wrong, scoreTwo.Missed, scoreTwo.Ignored, scoreTwo.NotJudged));

        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync($"/runs/{one.Id}/compare/{one.Id}/review")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/runs/{one.Id}/compare/999999/review")).StatusCode);
    }
}
