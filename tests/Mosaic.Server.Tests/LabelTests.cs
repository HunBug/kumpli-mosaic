using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dapper;
using Mosaic.Contracts;
using Mosaic.TestKit;
using Npgsql;

namespace Mosaic.Server.Tests;

public class LabelTests(PostgresFixture postgres)
{
    private static readonly RegionDto Here = new([0.3, 0.1, 0.2, 0.3]);

    private static JsonElement Data(object value) => JsonSerializer.SerializeToElement(value);

    private static async Task<Dictionary<string, long>> AssetsAsync(MosaicApp app)
    {
        await using var conn = new NpgsqlConnection(app.ConnectionString);
        return (await conn.QueryAsync<(string Path, long Id)>("select rel_path, asset_id from asset_path")).ToDictionary(p => Path.GetFileNameWithoutExtension(p.Path), p => p.Id);
    }

    /// <summary>A run of a made-up tool that says a level of each photo, and with <paramref name="box"/> one labelled box in the first.</summary>
    private static async Task<RunDto> RunAsync(HttpClient client, long sample, string tool, Func<long, (string Level, double Score)> says, long? box = null)
    {
        await client.PostAsJsonAsync("/runners/hello", new RunnerHelloRequest("r-" + tool, [new ToolInfo(tool, "1", ["photo"], ["nsfw"])]));
        var run = await (await client.PostAsJsonAsync("/runs", new CreateRunRequest(tool, sample))).Content.ReadFromJsonAsync<RunDto>();
        var items = await (await client.PostAsJsonAsync("/work/lease", new LeaseRequest("r-" + tool, 10))).Content.ReadFromJsonAsync<List<WorkItem>>();
        foreach (var item in items!)
        {
            var (level, score) = says(item.AssetId);
            List<FindingDto> findings = [new("nsfw", null, score, Data(new { label = "level: " + level, level }))];
            if (item.AssetId == box) findings.Add(new("body", Here, 0.8, Data(new { label = "belly, exposed" })));
            var stored = await client.PostAsJsonAsync("/work/result", new WorkResult("r-" + tool, item.RunId, item.AssetId, true, findings));
            Assert.True(stored.IsSuccessStatusCode, await stored.Content.ReadAsStringAsync());
        }
        return run!;
    }

    [Fact]
    public async Task A_photo_gets_a_level_from_a_person_and_the_sheet_shows_it_beside_what_the_tools_said()
    {
        await using var app = await MosaicApp.StartAsync(postgres);
        await app.ScanAsync("faces");
        var client = app.CreateClient();
        var assets = await AssetsAsync(app);
        var (lisa, watch, pearl) = (assets["mona-lisa"], assets["night-watch"], assets["pearl-earring"]);
        var sample = (await (await client.PostAsJsonAsync("/samples", new CreateSampleRequest("faces", "fixtures", "faces"))).Content.ReadFromJsonAsync<SampleDto>())!;

        var old = await RunAsync(client, sample.Id, "levels", _ => ("none", 0));
        var levels = await RunAsync(client, sample.Id, "levels", id => id == lisa ? ("nude", 0.9) : id == watch ? ("mild", 0.6) : ("none", 0.01), box: lisa);
        var plain = await RunAsync(client, sample.Id, "plain", id => id == pearl ? ("none", 0.2) : ("nsfw", 0.8));

        // A level is a fact with a value; a wrong value, a missing one, or a value on a face fact is refused.
        var given = await client.PostAsJsonAsync("/facts", new CreateFactRequest(lisa, "level", "yes", Value: "nude", By: "boo"));
        Assert.Equal(HttpStatusCode.Created, given.StatusCode);
        var fact = (await given.Content.ReadFromJsonAsync<FactDto>())!;
        Assert.Equal(("level", "nude", true), (fact.Kind, fact.Value, fact.IsCurrent));
        foreach (var refused in new[]
        {
            new CreateFactRequest(watch, "level", "yes", Value: "naughty"), new CreateFactRequest(watch, "level", "yes"),
            new CreateFactRequest(watch, "level", "no", Value: "nude"), new CreateFactRequest(watch, "face", "yes", Here, Value: "nude"),
            new CreateFactRequest(watch, "body", "yes", Here),
        })
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/facts", refused)).StatusCode);
        // Corrected: the new one replaces the old one. And a plain photo gets its level too.
        var better = (await (await client.PostAsJsonAsync("/facts", new CreateFactRequest(lisa, "level", "yes", Value: "explicit", Replaces: fact.Id, By: "boo"))).Content.ReadFromJsonAsync<FactDto>())!;
        await client.PostAsJsonAsync("/facts", new CreateFactRequest(pearl, "level", "yes", Value: "none", By: "boo"));

        var sheet = (await client.GetFromJsonAsync<LabelSheetDto>($"/samples/{sample.Id}/labels"))!;
        // Of each tool the newest run; the older run of "levels" is not asked.
        Assert.Equal([("levels", levels.Id, true), ("plain", plain.Id, false)], sheet.Runs.Select(r => (r.Tool, r.RunId, r.Boxes)));
        Assert.DoesNotContain(sheet.Runs, r => r.RunId == old.Id);
        Assert.Equal(3, sheet.Items.Count);
        var byAsset = sheet.Items.ToDictionary(item => item.Asset.Id);
        Assert.Equal((better.Id, "explicit"), (byAsset[lisa].Level!.Id, byAsset[lisa].Level!.Value));
        Assert.Null(byAsset[watch].Level);
        Assert.Equal("none", byAsset[pearl].Level!.Value);
        Assert.Equal([(levels.Id, "nude", 0.9), (plain.Id, "nsfw", 0.8)], byAsset[lisa].Says.Select(s => (s.RunId, s.Level, s.Score)));
        Assert.Equal([(levels.Id, "none", 0.01), (plain.Id, "none", 0.2)], byAsset[pearl].Says.Select(s => (s.RunId, s.Level, s.Score)));

        // The value is in the plain file, and only on the facts that have one.
        var lines = Directory.GetFiles(app.FactsDir, "facts-*.jsonl").SelectMany(File.ReadAllLines).Select(line => JsonDocument.Parse(line).RootElement).ToList();
        Assert.Equal(["nude", "explicit", "none"], lines.Select(line => line.GetProperty("value").GetString()));

        // One photo's boxes: what the tools found, and what a person said of boxes in it (also one drawn by hand).
        var none = (await client.GetFromJsonAsync<LabelBoxesDto>($"/samples/{sample.Id}/labels/{watch}"))!;
        Assert.Empty(none.Boxes);
        var boxes = (await client.GetFromJsonAsync<LabelBoxesDto>($"/samples/{sample.Id}/labels/{lisa}"))!;
        var box = Assert.Single(boxes.Boxes);
        Assert.Equal((levels.Id, "belly, exposed", 0.8), (box.RunId, box.Label, Math.Round(box.Score!.Value, 2)));
        Assert.Empty(boxes.Facts);
        var no = await client.PostAsJsonAsync("/facts", new CreateFactRequest(lisa, "body", "no", FromFinding: box.FindingId, Value: box.Label, By: "boo"));
        Assert.Equal(HttpStatusCode.Created, no.StatusCode);
        await client.PostAsJsonAsync("/facts", new CreateFactRequest(lisa, "body", "yes", new RegionDto([0.5, 0.5, 0.2, 0.2]), Value: "female breast, covered", By: "boo"));
        boxes = (await client.GetFromJsonAsync<LabelBoxesDto>($"/samples/{sample.Id}/labels/{lisa}"))!;
        Assert.Equal([("no", "belly, exposed"), ("yes", "female breast, covered")], boxes.Facts.Select(f => (f.Answer, f.Value!)));

        // The score of the run that gives boxes: its one box was rejected (wrong), and it found nothing where the
        // person drew one (missed). The run without boxes is not listed.
        var score = Assert.Single((await client.GetFromJsonAsync<List<LabelBoxScoreDto>>($"/samples/{sample.Id}/labels/box-score"))!);
        Assert.Equal((levels.Id, 0, 1, 1, 0.0, 0.0), (score.RunId, score.Right, score.Wrong, score.Missed, score.Precision, score.Recall));
        Assert.Equal([new LabelCountDto("belly, exposed", 0, 1, 0), new LabelCountDto("female breast, covered", 0, 0, 1)], score.ByLabel);
        // Said right after all (a new fact replaces the "no"): now it is right.
        await client.PostAsJsonAsync("/facts", new CreateFactRequest(lisa, "body", "yes", FromFinding: box.FindingId, Value: box.Label, Replaces: boxes.Facts[0].Id, By: "boo"));
        score = Assert.Single((await client.GetFromJsonAsync<List<LabelBoxScoreDto>>($"/samples/{sample.Id}/labels/box-score"))!);
        Assert.Equal((1, 0, 1, 1.0, 0.5), (score.Right, score.Wrong, score.Missed, score.Precision, score.Recall));
    }

    /// <summary>
    /// Made-up photos with an embedding each (a run of a made-up "siglip"): the level shows along one direction.
    /// Every tenth photo is a near copy of the one before it. Returns the sample and, per photo, its id and true level.
    /// </summary>
    private static async Task<(long Sample, List<(long Asset, int Rank)> Photos)> MadeUpPhotosAsync(MosaicApp app, int count)
    {
        await using var conn = new NpgsqlConnection(app.ConnectionString);
        var sample = await conn.ExecuteScalarAsync<long>("insert into sample (name, description) values ('made-up', 'made-up photos') returning id");
        var run = await conn.ExecuteScalarAsync<long>($"insert into run (tool, tool_version, sample_id) values ('siglip', 'made-up', {sample}) returning id");
        var random = new Random(7);
        var photos = new List<(long, int)>();
        float[]? last = null;
        for (var i = 0; i < count; i++)
        {
            var rank = i % 10 < 6 ? 0 : i % 10 < 8 ? 1 : i % 10 < 9 ? 2 : 3;
            var v = new float[16];
            for (var d = 0; d < v.Length; d++) v[d] = (float)((random.NextDouble() - 0.5) * 0.3);
            v[0] += 1;
            v[1] += rank * 0.25f;
            if (i % 10 == 5 && last is not null) v = [.. last.Select(x => x + 0.001f)];   // a second shot of the same moment
            var length = MathF.Sqrt(v.Sum(x => x * x));
            v = [.. v.Select(x => x / length)];
            if (i % 10 == 4) last = v;
            var asset = await conn.ExecuteScalarAsync<long>("insert into asset (sha256, size, media_type) values (@sha, 1, 'photo') returning id", new { sha = i.ToString("x64") });
            await conn.ExecuteAsync($"insert into sample_asset (sample_id, asset_id, position) values ({sample}, {asset}, {i})");
            await conn.ExecuteAsync($"insert into run_item (run_id, asset_id, state) values ({run}, {asset}, 'done')");
            var finding = await conn.ExecuteScalarAsync<long>($"insert into finding (run_id, asset_id, kind) values ({run}, {asset}, 'photo') returning id");
            await conn.ExecuteAsync("insert into finding_embedding (finding_id, model, dims, embedding) values (@finding, 'siglip2-b16-webli', 16, @vector::vector)",
                new { finding, vector = "[" + string.Join(',', v.Select(x => x.ToString(System.Globalization.CultureInfo.InvariantCulture))) + "]" });
            photos.Add((asset, rank));
        }
        return (sample, photos);
    }

    [Fact]
    public async Task Our_own_model_learns_from_the_levels_given_and_the_most_useful_photos_come_first()
    {
        await using var app = await MosaicApp.StartAsync(postgres);
        var client = app.CreateClient();
        var (sample, photos) = await MadeUpPhotosAsync(app, 300);
        string[] levels = ["none", "mild", "nude", "explicit"];

        // Before anything is judged: nothing to learn from, said in words; the useful order still works.
        var early = await client.PostAsync($"/samples/{sample}/labels/train", null);
        Assert.Equal(HttpStatusCode.BadRequest, early.StatusCode);
        Assert.Contains("Too few levels", await early.Content.ReadAsStringAsync());
        var order = (await client.GetFromJsonAsync<List<long>>($"/samples/{sample}/labels/useful"))!;
        Assert.Equal(300, order.Count);
        // A second shot of the same moment waits: each near copy comes after its original, far down the list.
        var place = order.Select((asset, i) => (asset, i)).ToDictionary(pair => pair.asset, pair => pair.i);
        var copies = Enumerable.Range(0, 30).Select(n => (Original: photos[n * 10 + 4].Asset, Copy: photos[n * 10 + 5].Asset)).ToList();
        Assert.True(copies.Count(pair => Math.Max(place[pair.Original], place[pair.Copy]) >= 250) >= 28, "the twin of a picked photo is left for the end");

        // The first 200 get their level; the model is trained.
        foreach (var (asset, rank) in photos.Take(200))
            await client.PostAsJsonAsync("/facts", new CreateFactRequest(asset, "level", "yes", Value: levels[rank], By: "boo"));
        var trained = (await (await client.PostAsync($"/samples/{sample}/labels/train", null)).Content.ReadFromJsonAsync<LabelTrainDto>())!;
        Assert.Equal(200, trained.Photos);
        Assert.Equal([("mild", 80, 120, true), ("nude", 40, 160, true), ("explicit", 20, 180, true)], trained.Cuts.Select(cut => (cut.Cut, cut.Are, cut.AreNot, cut.Learnt)));
        Assert.All(trained.Cuts, cut => Assert.True(cut.Sorted > 0.8 && cut.SortedWithHalf is not null, $"{cut.Cut}: {cut.Sorted}"));
        Assert.StartsWith("On siglip2-b16-webli: learnt from 200 photos with a level. On photos it had not seen, nude or more: AP 0.", trained.Note);

        // It is a run like a tool's: in the sheet, with a level for every photo, right for most of those it never saw.
        var sheet = (await client.GetFromJsonAsync<LabelSheetDto>($"/samples/{sample}/labels"))!;
        var own = Assert.Single(sheet.Runs);
        Assert.Equal(("own-levels:siglip2-b16-webli", trained.RunId, trained.Note), (own.Tool, own.RunId, own.Note));
        var said = sheet.Items.ToDictionary(item => item.Asset.Id, item => item.Says.Single());
        var fresh = photos.Skip(200).ToList();
        Assert.True(fresh.Count(photo => said[photo.Asset].Level == levels[photo.Rank]) >= 75, "most of the 100 unseen photos get their level");
        Assert.True(fresh.Where(photo => photo.Rank >= 2).All(photo => said[photo.Asset].Score > 0.5), "what is nude or more is surely not plain");

        // Now the order comes from the model: only photos without a level, and again no twins near the top.
        order = (await client.GetFromJsonAsync<List<long>>($"/samples/{sample}/labels/useful"))!;
        Assert.Equal(100, order.Count);
        Assert.All(order, asset => Assert.Contains(fresh, photo => photo.Asset == asset));

        // Trained again after more levels: one model per sample, the old one is gone.
        foreach (var (asset, rank) in photos.Skip(200).Take(50))
            await client.PostAsJsonAsync("/facts", new CreateFactRequest(asset, "level", "yes", Value: levels[rank], By: "boo"));
        var again = (await (await client.PostAsync($"/samples/{sample}/labels/train", null)).Content.ReadFromJsonAsync<LabelTrainDto>())!;
        Assert.Equal(250, again.Photos);
        var runs = (await client.GetFromJsonAsync<List<RunDto>>("/runs"))!.Where(run => run.Tool.StartsWith("own-levels", StringComparison.Ordinal)).ToList();
        Assert.Equal(again.RunId, Assert.Single(runs).Id);
    }

    [Fact]
    public async Task Levels_come_back_from_the_plain_files_with_their_value()
    {
        string factsDir;
        await using (var first = await MosaicApp.StartAsync(postgres))
        {
            factsDir = first.FactsDir;
            await first.ScanAsync("faces");
            var client = first.CreateClient();
            var lisa = (await AssetsAsync(first))["mona-lisa"];
            await client.PostAsJsonAsync("/facts", new CreateFactRequest(lisa, "level", "yes", Value: "mild", By: "boo"));
            await client.PostAsJsonAsync("/facts", new CreateFactRequest(lisa, "face", "yes", Here, By: "boo"));
        }
        await using var second = await MosaicApp.StartAsync(postgres, settings: new Dictionary<string, string> { ["Mosaic:FactsDir"] = factsDir });
        var again = second.CreateClient();
        Assert.Equal(new FactRestoreDto(1, 2, 2, 0, 0, 1), await (await again.PostAsync("/facts/restore", null)).Content.ReadFromJsonAsync<FactRestoreDto>());
        await second.ScanAsync("faces");
        var asset = (await AssetsAsync(second))["mona-lisa"];
        var facts = (await again.GetFromJsonAsync<List<FactDto>>($"/assets/{asset}/facts"))!;
        Assert.Equal([("level", "mild"), ("face", null)], facts.Select(f => (f.Kind, f.Value)));
    }
}
