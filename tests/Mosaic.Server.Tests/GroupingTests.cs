using System.Net;
using System.Net.Http.Json;
using Mosaic.Contracts;
using Mosaic.TestKit;

namespace Mosaic.Server.Tests;

public class GroupingTests(PostgresFixture postgres)
{
    private static readonly double[] Left = [0.10, 0.10, 0.20, 0.20];
    private static readonly double[] Right = [0.60, 0.10, 0.20, 0.20];

    private static EmbeddingDto Along(int axis, float tilt = 0)
    {
        var v = new float[4];
        v[axis] = MathF.Cos(tilt);
        v[(axis + 1) % 4] = MathF.Sin(tilt);
        return new EmbeddingDto("test-model", v);
    }

    /// <summary>A finished run: in every picture the same person on the left, and somebody else each time on the right.</summary>
    private static async Task<RunDto> RunAsync(HttpClient client)
    {
        await client.PostAsJsonAsync("/runners/hello", new RunnerHelloRequest("r", [new ToolInfo("facefinder", "1", ["photo"], ["face"])]));
        var sample = await (await client.PostAsJsonAsync("/samples", new CreateSampleRequest("faces", "fixtures", "faces"))).Content.ReadFromJsonAsync<SampleDto>();
        var run = await (await client.PostAsJsonAsync("/runs", new CreateRunRequest("facefinder", sample!.Id))).Content.ReadFromJsonAsync<RunDto>();
        var items = await (await client.PostAsJsonAsync("/work/lease", new LeaseRequest("r", 10))).Content.ReadFromJsonAsync<List<WorkItem>>();
        var n = 0;
        foreach (var item in items!.OrderBy(item => item.AssetId))
        {
            var stored = await client.PostAsJsonAsync("/work/result", new WorkResult("r", item.RunId, item.AssetId, true,
            [
                new FindingDto("face", new RegionDto(Left), 0.9, Embedding: Along(0, n * 0.05f)),
                new FindingDto("face", new RegionDto(Right), 0.8, Embedding: Along(n + 1)),
            ]));
            Assert.Equal(HttpStatusCode.NoContent, stored.StatusCode);
            n++;
        }
        return run!;
    }

    [Fact]
    public async Task The_faces_of_a_run_are_grouped_and_the_review_carries_the_groups()
    {
        await using var app = await MosaicApp.StartAsync(postgres);
        await app.ScanAsync("faces");
        var client = app.CreateClient();
        var run = await RunAsync(client);

        Assert.Null((await client.GetFromJsonAsync<RunReviewDto>($"/runs/{run.Id}/review"))!.GroupRun);

        var response = await client.PostAsJsonAsync($"/runs/{run.Id}/group", new GroupRequest(MaxDistance: 0.2));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var made = (await response.Content.ReadFromJsonAsync<GroupingDto>())!;
        Assert.Equal((run.Id, "test-model", 0.2, 3), (made.SourceRun, made.Model, made.MaxDistance, made.MinFaces));
        Assert.Equal((6, 1, 3, 3), (made.Faces, made.Groups, made.Grouped, made.Largest));
        // The grouping is a run of its own: finished, with one finding per grouped face.
        Assert.Equal((BuiltInTool.GroupFaces, RunState.Done, 3, 3, 3), (made.Run.Tool, made.Run.State, made.Run.Total, made.Run.Done, made.Run.Findings));

        var review = (await client.GetFromJsonAsync<RunReviewDto>($"/runs/{run.Id}/review"))!;
        Assert.Equal(made.Run.Id, review.GroupRun);
        Assert.All(review.Items.Where(i => i.Region.Box![0] < 0.5), item => Assert.Equal(0, item.Group));   // the same person: group 0
        Assert.All(review.Items.Where(i => i.Region.Box![0] > 0.5), item => Assert.Null(item.Group));       // seen once each: no group

        // Grouped again with a bar nobody passes: the review follows the newest grouping.
        var strict = (await (await client.PostAsJsonAsync($"/runs/{run.Id}/group", new GroupRequest(MaxDistance: 0.0001))).Content.ReadFromJsonAsync<GroupingDto>())!;
        Assert.Equal((0, 0), (strict.Groups, strict.Grouped));
        Assert.All((await client.GetFromJsonAsync<RunReviewDto>($"/runs/{run.Id}/review"))!.Items, item => Assert.Null(item.Group));

        // The other method, held against the first grouping: here they agree on every face.
        var whispers = (await (await client.PostAsJsonAsync($"/runs/{run.Id}/group", new GroupRequest(MaxDistance: 0.2, Method: GroupMethod.Whispers))).Content.ReadFromJsonAsync<GroupingDto>())!;
        Assert.Equal((GroupMethod.Whispers, 1, 3), (whispers.Method, whispers.Groups, whispers.Grouped));
        var same = (await client.GetFromJsonAsync<RunReviewDto>($"/runs/{run.Id}/review?grouping={whispers.Run.Id}&against={made.Run.Id}"))!;
        Assert.Equal(whispers.Run.Id, same.GroupRun);
        Assert.All(same.Items, item => Assert.False(item.GroupDiffers));
        // Against the grouping that found nothing: the three grouped faces are where they differ.
        var differing = (await client.GetFromJsonAsync<RunReviewDto>($"/runs/{run.Id}/review?grouping={made.Run.Id}&against={strict.Run.Id}"))!;
        Assert.Equal(3, differing.Items.Count(item => item.GroupDiffers));
        Assert.All(differing.Items.Where(item => item.GroupDiffers), item => Assert.Equal(0, item.Group));

        // Small faces can be left out: with a bar above every face nothing is left to group.
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync($"/runs/{run.Id}/group", new GroupRequest(MinSize: 0.5))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync($"/runs/{run.Id}/group", new GroupRequest(Method: "magic"))).StatusCode);

        // Two of the three alike faces are named as one person, and one stranger as another: the groupings get numbers.
        var one = await (await client.PostAsJsonAsync("/persons", new CreatePersonRequest("Maa"))).Content.ReadFromJsonAsync<PersonDto>();
        var two = await (await client.PostAsJsonAsync("/persons", new CreatePersonRequest("Boo"))).Content.ReadFromJsonAsync<PersonDto>();
        var lefts = review.Items.Where(i => i.Region.Box![0] < 0.5).ToList();
        var right = review.Items.First(i => i.Region.Box![0] > 0.5);
        foreach (var left in lefts.Take(2))
            await client.PostAsJsonAsync("/facts", new CreateFactRequest(left.Asset.Id, "person", "yes", FromFinding: left.FindingId, PersonId: one!.Id, By: "boo"));
        await client.PostAsJsonAsync("/facts", new CreateFactRequest(right.Asset.Id, "person", "yes", FromFinding: right.FindingId, PersonId: two!.Id, By: "boo"));
        var listed = (await client.GetFromJsonAsync<List<GroupingDto>>($"/runs/{run.Id}/groupings"))!;
        Assert.Equal([whispers.Run.Id, strict.Run.Id, made.Run.Id], listed.Select(g => g.Run.Id));   // the newest first
        Assert.Equal([(1, 0, 0), (0, 0, 1), (1, 0, 0)], listed.Select(g => (g.Right, g.WronglyJoined, g.WronglySplit)));

        // What cannot be grouped is refused.
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync($"/runs/{made.Run.Id}/group", new GroupRequest())).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync($"/runs/{run.Id}/group", new GroupRequest(MinFaces: 1))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync($"/runs/{run.Id}/group", new GroupRequest(MaxDistance: 2))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync("/runs/999999/group", new GroupRequest())).StatusCode);

        // The groupings go when their run goes.
        Assert.Equal(4, (await client.GetFromJsonAsync<List<RunDto>>("/runs"))!.Count);
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/runs/{run.Id}")).StatusCode);
        Assert.Empty((await client.GetFromJsonAsync<List<RunDto>>("/runs"))!);
    }

    [Fact]
    public async Task Who_is_this_offers_the_persons_whose_named_faces_look_alike()
    {
        await using var app = await MosaicApp.StartAsync(postgres);
        await app.ScanAsync("faces");
        var client = app.CreateClient();
        var run = await RunAsync(client);
        var items = (await client.GetFromJsonAsync<RunReviewDto>($"/runs/{run.Id}/review"))!.Items;
        var lefts = items.Where(i => i.Region.Box![0] < 0.5).OrderBy(i => i.Asset.Id).ToList();
        var rights = items.Where(i => i.Region.Box![0] > 0.5).OrderBy(i => i.Asset.Id).ToList();

        // Nobody is named yet: nothing to offer.
        Assert.Empty((await client.GetFromJsonAsync<List<WhoDto>>($"/findings/{lefts[1].FindingId}/who"))!);

        var maa = await (await client.PostAsJsonAsync("/persons", new CreatePersonRequest("Maa"))).Content.ReadFromJsonAsync<PersonDto>();
        var boo = await (await client.PostAsJsonAsync("/persons", new CreatePersonRequest("Boo"))).Content.ReadFromJsonAsync<PersonDto>();
        await client.PostAsJsonAsync("/facts", new CreateFactRequest(lefts[0].Asset.Id, "person", "yes", FromFinding: lefts[0].FindingId, PersonId: maa!.Id, By: "boo"));
        await client.PostAsJsonAsync("/facts", new CreateFactRequest(rights[0].Asset.Id, "person", "yes", FromFinding: rights[0].FindingId, PersonId: boo!.Id, By: "boo"));

        // The same person in another picture: Maa, very near. Boo's one named face is far off and not offered.
        var who = (await client.GetFromJsonAsync<List<WhoDto>>($"/findings/{lefts[1].FindingId}/who"))!.Single();
        Assert.Equal(("Maa", 1), (who.Person.Name, who.Faces));
        Assert.InRange(who.Distance, 0, 0.01);
        // With a wider bar the far one is offered too, after the near one.
        var wide = (await client.GetFromJsonAsync<List<WhoDto>>($"/findings/{lefts[1].FindingId}/who?maxDistance=2"))!;
        Assert.Equal(["Maa", "Boo"], wide.Select(w => w.Person.Name));
        // A face is never offered its own name as a guess.
        Assert.DoesNotContain((await client.GetFromJsonAsync<List<WhoDto>>($"/findings/{lefts[0].FindingId}/who"))!, w => w.Person.Name == "Maa");
        Assert.Empty((await client.GetFromJsonAsync<List<WhoDto>>("/findings/999999/who"))!);

        // The other way round: where else is Maa? The other left faces, the likeliest first; not her named face
        // itself, and nobody who looks like somebody else.
        var like = (await client.GetFromJsonAsync<List<LooksLikeDto>>($"/runs/{run.Id}/looks-like/{maa.Id}"))!;
        Assert.Equal(lefts.Skip(1).Select(i => i.FindingId!.Value).Order(), like.Select(l => l.FindingId).Order());
        Assert.Equal(like.Select(l => l.Distance).Order(), like.Select(l => l.Distance));
        Assert.All(like, l => Assert.InRange(l.Distance, 0, 0.05));
        Assert.Empty((await client.GetFromJsonAsync<List<LooksLikeDto>>($"/runs/{run.Id}/looks-like/999999"))!);

        // The same as numbers, for every person at once: two faces wait for Maa, none for Boo (nobody looks like him).
        var waiting = (await client.GetFromJsonAsync<List<OpenCountDto>>($"/runs/{run.Id}/looks-like"))!;
        Assert.Equal([("Maa", 2)], waiting.Select(w => (w.Person.Name, w.Open)));
        // "Not Maa" on one of them, "not a face" on the other: nothing waits any more.
        await client.PostAsJsonAsync("/facts", new CreateFactRequest(lefts[1].Asset.Id, "person", "no", FromFinding: lefts[1].FindingId, PersonId: maa.Id, By: "boo"));
        Assert.Equal(1, (await client.GetFromJsonAsync<List<OpenCountDto>>($"/runs/{run.Id}/looks-like"))!.Single().Open);
        await client.PostAsJsonAsync("/facts", new CreateFactRequest(lefts[2].Asset.Id, "face", "no", FromFinding: lefts[2].FindingId, By: "boo"));
        Assert.Empty((await client.GetFromJsonAsync<List<OpenCountDto>>($"/runs/{run.Id}/looks-like"))!);

        // ---- A review in pages: what to show, in which order, how many; the numbers of the whole run come along ----
        var everything = (await client.GetFromJsonAsync<RunReviewDto>($"/runs/{run.Id}/review"))!;
        Assert.Equal((items.Count, items.Count), (everything.Items.Count, everything.Total));
        var page = (await client.GetFromJsonAsync<RunReviewDto>($"/runs/{run.Id}/review?show=unnamed&order=largest&limit=2&offset=1"))!;
        // Two are named, one is said to be no face: the rest has no name.
        Assert.Equal((2, items.Count - 3), (page.Items.Count, page.Total));
        Assert.All(page.Items, item => Assert.Null(item.Person));
        var sizes = (await client.GetFromJsonAsync<RunReviewDto>($"/runs/{run.Id}/review?order=largest"))!.Items.Select(i => Math.Max(i.Region.Box![2], i.Region.Box[3])).ToList();
        Assert.Equal(sizes.OrderDescending(), sizes);
        Assert.Equal(new ReviewCountsDto(items.Count, 0, 1, 0, 2, 0, 0), page.Counts);
        Assert.Equal(["Maa"], (await client.GetFromJsonAsync<RunReviewDto>($"/runs/{run.Id}/review?person={maa.Id}"))!.Items.Select(i => i.Person!.Person!.Name));
        Assert.Equal(1, (await client.GetFromJsonAsync<RunReviewDto>($"/runs/{run.Id}/review?show=judged"))!.Total);
        var large = (await client.GetFromJsonAsync<RunReviewDto>($"/runs/{run.Id}/review?minSize=0.99"))!;
        Assert.Equal((0, items.Count), (large.Total, large.Counts!.LeftOut));
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, (await client.GetAsync($"/runs/{run.Id}/review?show=some")).StatusCode);
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, (await client.GetAsync($"/runs/{run.Id}/review?limit=0")).StatusCode);
    }

    [Fact]
    public async Task The_default_tools_are_kept_on_the_server()
    {
        await using var app = await MosaicApp.StartAsync(postgres);
        var client = app.CreateClient();
        Assert.Empty((await client.GetFromJsonAsync<List<string>>("/settings/default-tools"))!);
        Assert.True((await client.PutAsJsonAsync("/settings/default-tools", new[] { "yunet", "insightface", "yunet", " " })).IsSuccessStatusCode);
        Assert.Equal(["insightface", "yunet"], (await client.GetFromJsonAsync<List<string>>("/settings/default-tools"))!);
        await client.PutAsJsonAsync("/settings/default-tools", new[] { "yunet" });
        Assert.Equal(["yunet"], (await client.GetFromJsonAsync<List<string>>("/settings/default-tools"))!);
    }
}
