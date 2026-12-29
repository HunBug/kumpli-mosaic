using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dapper;
using Mosaic.Contracts;
using Mosaic.TestKit;
using Npgsql;

namespace Mosaic.Server.Tests;

public class FactTests(PostgresFixture postgres)
{
    private static readonly RegionDto Here = new([0.3, 0.1, 0.2, 0.3]);

    private static async Task<long> AssetIdAsync(MosaicApp app, string relPath)
    {
        await using var conn = new NpgsqlConnection(app.ConnectionString);
        return await conn.ExecuteScalarAsync<long>("select asset_id from asset_path where rel_path = @relPath", new { relPath });
    }

    private static async Task<FactDto> AddAsync(HttpClient client, CreateFactRequest request)
    {
        var response = await client.PostAsJsonAsync("/facts", request);
        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<FactDto>())!;
    }

    private static async Task<PersonDto> PersonAsync(HttpClient client, string name, string kind = "person") =>
        (await (await client.PostAsJsonAsync("/persons", new CreatePersonRequest(name, kind))).Content.ReadFromJsonAsync<PersonDto>())!;

    private static List<JsonElement> FileLines(MosaicApp app) =>
        [.. Directory.GetFiles(app.FactsDir, "facts-*.jsonl").Order().SelectMany(File.ReadAllLines).Select(line => JsonDocument.Parse(line).RootElement)];

    /// <summary>A run with one finding, made through the API the way a worker would.</summary>
    private static async Task<(long RunId, StoredFindingDto Finding)> RunWithOneFindingAsync(HttpClient client, long assetId)
    {
        await client.PostAsJsonAsync("/runners/hello", new RunnerHelloRequest("r", [new ToolInfo("facefinder", "2.1", ["photo"], ["face"])]));
        var sample = await (await client.PostAsJsonAsync("/samples", new CreateSampleRequest("faces", "fixtures", "faces"))).Content.ReadFromJsonAsync<SampleDto>();
        var run = await (await client.PostAsJsonAsync("/runs", new CreateRunRequest("facefinder", sample!.Id))).Content.ReadFromJsonAsync<RunDto>();
        var items = await (await client.PostAsJsonAsync("/work/lease", new LeaseRequest("r", 10))).Content.ReadFromJsonAsync<List<WorkItem>>();
        foreach (var item in items!)
            await client.PostAsJsonAsync("/work/result", new WorkResult("r", item.RunId, item.AssetId, true,
                item.AssetId == assetId ? [new FindingDto("face", Here, 0.91)] : []));
        var finding = (await client.GetFromJsonAsync<List<StoredFindingDto>>($"/runs/{run!.Id}/findings"))!.Single();
        return (run.Id, finding);
    }

    [Fact]
    public async Task A_fact_is_stored_and_written_to_the_plain_file_by_content_hash()
    {
        await using var app = await MosaicApp.StartAsync(postgres);
        await app.ScanAsync("faces");
        var client = app.CreateClient();
        var asset = await AssetIdAsync(app, "faces/mona-lisa.jpg");
        var lisa = await PersonAsync(client, "Lisa");

        var face = await AddAsync(client, new CreateFactRequest(asset, "face", "yes", Here, By: "boo"));
        var who = await AddAsync(client, new CreateFactRequest(asset, "person", "yes", Here, lisa.Id, By: "boo"));

        Assert.True(face.IsCurrent);
        Assert.Equal(("boo", "Lisa"), (who.CreatedBy, who.Person!.Name));
        Assert.Equal(2, (await client.GetFromJsonAsync<List<FactDto>>($"/assets/{asset}/facts"))!.Count);

        var lines = FileLines(app);
        Assert.Equal(2, lines.Count);
        var sha = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(Path.Combine(Fixtures.Archive, "faces/mona-lisa.jpg"))));
        Assert.All(lines, line => Assert.Equal(sha, line.GetProperty("sha256").GetString()));
        Assert.Equal(lisa.Uid, lines[1].GetProperty("person").GetProperty("uid").GetGuid());
        Assert.Equal(who.Uid, lines[1].GetProperty("uid").GetGuid());
        // Nothing in a line depends on this database: no database numbers, no paths.
        Assert.DoesNotContain("assetId", lines[1].GetRawText());
        Assert.DoesNotContain("faces/", lines[1].GetRawText());
    }

    [Fact]
    public async Task A_fact_made_from_a_finding_outlives_the_run()
    {
        await using var app = await MosaicApp.StartAsync(postgres);
        await app.ScanAsync("faces");
        var client = app.CreateClient();
        var asset = await AssetIdAsync(app, "faces/pearl-earring.jpg");
        var (runId, finding) = await RunWithOneFindingAsync(client, asset);

        // "Yes, this is a face": the region and where it came from are copied into the fact.
        var fact = await AddAsync(client, new CreateFactRequest(asset, "face", "yes", FromFinding: finding.Id, By: "boo"));
        Assert.Equal(Here.Box, fact.Region!.Box);
        Assert.Equal(("facefinder", "2.1"), (fact.Source.GetProperty("tool").GetString(), fact.Source.GetProperty("toolVersion").GetString()));

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/runs/{runId}")).StatusCode);

        var after = Assert.Single((await client.GetFromJsonAsync<List<FactDto>>($"/assets/{asset}/facts"))!);
        Assert.Equal(fact.Uid, after.Uid);
        Assert.Equal("facefinder", after.Source.GetProperty("tool").GetString());
        // A finding of a deleted run can no longer be confirmed, and says why.
        var late = await client.PostAsJsonAsync("/facts", new CreateFactRequest(asset, "face", "yes", FromFinding: finding.Id));
        Assert.Equal(HttpStatusCode.BadRequest, late.StatusCode);
    }

    [Fact]
    public async Task A_correction_and_an_undo_are_new_facts_and_the_history_stays()
    {
        await using var app = await MosaicApp.StartAsync(postgres);
        await app.ScanAsync("faces");
        var client = app.CreateClient();
        var asset = await AssetIdAsync(app, "faces/mona-lisa.jpg");
        var lisa = await PersonAsync(client, "Lisa");
        var other = await PersonAsync(client, "Someone else");

        var wrong = await AddAsync(client, new CreateFactRequest(asset, "person", "yes", Here, other.Id, By: "boo"));
        var right = await AddAsync(client, new CreateFactRequest(asset, "person", "yes", Here, lisa.Id, Replaces: wrong.Id, By: "maa"));

        var current = Assert.Single((await client.GetFromJsonAsync<List<FactDto>>($"/assets/{asset}/facts"))!);
        Assert.Equal((right.Id, "Lisa", wrong.Id), (current.Id, current.Person!.Name, current.Replaces));

        // The old fact was replaced once; a second correction of it is refused, so no history can fork.
        var fork = await client.PostAsJsonAsync("/facts", new CreateFactRequest(asset, "person", "no", Here, other.Id, Replaces: wrong.Id));
        Assert.Equal(HttpStatusCode.Conflict, fork.StatusCode);

        // Undo takes the newest back and says nothing instead.
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsync($"/facts/{right.Id}/withdraw?by=boo", null)).StatusCode);
        Assert.Empty((await client.GetFromJsonAsync<List<FactDto>>($"/assets/{asset}/facts"))!);

        var history = (await client.GetFromJsonAsync<List<FactDto>>($"/assets/{asset}/facts?history=true"))!;
        Assert.Equal(["yes", "yes", "withdrawn"], history.Select(f => f.Answer));
        Assert.All(history, f => Assert.False(f.IsCurrent));
        Assert.Equal(3, FileLines(app).Count);

        // Renaming a person changes the label, not the facts.
        await client.PutAsJsonAsync($"/persons/{lisa.Id}", new RenamePersonRequest("Lisa Gherardini"));
        Assert.Contains((await client.GetFromJsonAsync<List<PersonDto>>("/persons"))!, p => p.Uid == lisa.Uid && p.Name == "Lisa Gherardini");
    }

    [Fact]
    public async Task The_database_itself_refuses_to_change_or_remove_a_fact()
    {
        await using var app = await MosaicApp.StartAsync(postgres);
        await app.ScanAsync("faces");
        var asset = await AssetIdAsync(app, "faces/mona-lisa.jpg");
        var fact = await AddAsync(app.CreateClient(), new CreateFactRequest(asset, "face", "yes", Here));

        await using var conn = new NpgsqlConnection(app.ConnectionString);
        foreach (var attempt in new[]
                 {
                     $"update fact set answer = 'no' where id = {fact.Id}",
                     $"delete from fact where id = {fact.Id}",
                     "truncate fact cascade",
                     // Removing the asset or the scan data under a fact is refused as well.
                     $"delete from asset where id = {asset}",
                 })
        {
            var refused = await Assert.ThrowsAsync<PostgresException>(() => conn.ExecuteAsync(attempt));
            Assert.True(refused.SqlState is "P0001" or "23503", attempt + " -> " + refused.MessageText);
        }
        Assert.Equal("yes", await conn.ExecuteScalarAsync<string>($"select answer from fact where id = {fact.Id}"));
    }

    [Fact]
    public async Task Facts_that_make_no_sense_are_refused_with_a_reason()
    {
        await using var app = await MosaicApp.StartAsync(postgres);
        await app.ScanAsync("faces");
        var client = app.CreateClient();
        var asset = await AssetIdAsync(app, "faces/mona-lisa.jpg");
        var other = await AssetIdAsync(app, "faces/night-watch.jpg");
        var lisa = await PersonAsync(client, "Lisa");
        var face = await AddAsync(client, new CreateFactRequest(asset, "face", "yes", Here));

        async Task<HttpStatusCode> PostAsync(CreateFactRequest request) => (await client.PostAsJsonAsync("/facts", request)).StatusCode;

        Assert.Equal(HttpStatusCode.BadRequest, await PostAsync(new CreateFactRequest(asset, "mood", "yes", Here)));
        Assert.Equal(HttpStatusCode.BadRequest, await PostAsync(new CreateFactRequest(asset, "face", "maybe", Here)));
        Assert.Equal(HttpStatusCode.BadRequest, await PostAsync(new CreateFactRequest(asset, "face", "yes")));                         // no region
        Assert.Equal(HttpStatusCode.BadRequest, await PostAsync(new CreateFactRequest(asset, "face", "yes", new RegionDto([0.9, 0.9, 0.5, 0.5]))));
        Assert.Equal(HttpStatusCode.BadRequest, await PostAsync(new CreateFactRequest(asset, "person", "yes", Here)));                 // no person
        Assert.Equal(HttpStatusCode.BadRequest, await PostAsync(new CreateFactRequest(asset, "face", "yes", Here, lisa.Id)));          // a person where none belongs
        Assert.Equal(HttpStatusCode.BadRequest, await PostAsync(new CreateFactRequest(asset, "person", "yes", Here, 999)));            // unknown person
        Assert.Equal(HttpStatusCode.BadRequest, await PostAsync(new CreateFactRequest(999999, "face", "yes", Here)));                  // unknown asset
        Assert.Equal(HttpStatusCode.BadRequest, await PostAsync(new CreateFactRequest(other, "face", "no", Here, Replaces: face.Id))); // another asset's fact
        Assert.Equal(HttpStatusCode.BadRequest, await PostAsync(new CreateFactRequest(asset, "face", "withdrawn", Here)));             // undo of nothing
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync("/facts/999999/withdraw", null)).StatusCode);

        Assert.Single(FileLines(app));
    }

    [Fact]
    public async Task All_facts_come_back_from_the_plain_files_into_an_empty_database()
    {
        Dictionary<Guid, string> Shape(IEnumerable<FactDto> facts, Dictionary<long, Guid> uidOf) => facts.ToDictionary(f => f.Uid, f =>
            $"{f.Kind} {f.Answer} {JsonSerializer.Serialize(f.Region)} {f.Person?.Uid} {f.Person?.Name} " +
            $"{(f.Replaces is { } r ? uidOf[r] : null)} {f.Source.GetRawText()} {f.CreatedBy} {f.CreatedAt:O} {f.IsCurrent}");

        async Task<List<FactDto>> AllFactsAsync(MosaicApp app, HttpClient client)
        {
            await using var conn = new NpgsqlConnection(app.ConnectionString);
            var all = new List<FactDto>();
            foreach (var asset in await conn.QueryAsync<long>("select distinct asset_id from fact"))
                all.AddRange((await client.GetFromJsonAsync<List<FactDto>>($"/assets/{asset}/facts?history=true"))!);
            return all;
        }

        // The first life: runs, facts from findings, a correction, an undo, a pet.
        string factsDir;
        Dictionary<Guid, string> before;
        string lisaSha;
        await using (var first = await MosaicApp.StartAsync(postgres))
        {
            factsDir = first.FactsDir;
            await first.ScanAsync("faces");
            var client = first.CreateClient();
            var lisaAsset = await AssetIdAsync(first, "faces/mona-lisa.jpg");
            var watch = await AssetIdAsync(first, "faces/night-watch.jpg");
            var lisa = await PersonAsync(client, "Lisa");
            var dog = await PersonAsync(client, "The dog in the corner", "pet");
            var (runId, finding) = await RunWithOneFindingAsync(client, lisaAsset);

            await AddAsync(client, new CreateFactRequest(lisaAsset, "face", "yes", FromFinding: finding.Id, By: "boo"));
            var wrong = await AddAsync(client, new CreateFactRequest(lisaAsset, "person", "yes", Here, dog.Id, By: "boo"));
            await AddAsync(client, new CreateFactRequest(lisaAsset, "person", "yes", Here, lisa.Id, Replaces: wrong.Id, By: "maa"));
            var slip = await AddAsync(client, new CreateFactRequest(watch, "face", "no", new RegionDto([0.5, 0.5, 0.1, 0.1]), By: "boo"));
            await client.PostAsync($"/facts/{slip.Id}/withdraw?by=boo", null);
            await AddAsync(client, new CreateFactRequest(watch, "person", "yes", new RegionDto([0.8, 0.7, 0.1, 0.1]), dog.Id, By: "maa"));
            await client.DeleteAsync($"/runs/{runId}");

            var facts = await AllFactsAsync(first, client);
            before = Shape(facts, facts.ToDictionary(f => f.Id, f => f.Uid));
            Assert.Equal(6, before.Count);
            await using var conn = new NpgsqlConnection(first.ConnectionString);
            lisaSha = (await conn.ExecuteScalarAsync<string>($"select sha256 from asset where id = {lisaAsset}"))!;
        }

        // The database is lost. A new, empty one gets the same facts folder. Nothing is scanned yet.
        await using var second = await MosaicApp.StartAsync(postgres, settings: new Dictionary<string, string> { ["Mosaic:FactsDir"] = factsDir });
        var again = second.CreateClient();
        var restore = await (await again.PostAsync("/facts/restore", null)).Content.ReadFromJsonAsync<FactRestoreDto>();
        Assert.Equal(new FactRestoreDto(1, 6, 6, 0, 2, 2), restore);

        var restored = await AllFactsAsync(second, again);
        Assert.Equal(before, Shape(restored, restored.ToDictionary(f => f.Id, f => f.Uid)));

        // Doing it again adds nothing, and restoring wrote nothing new into the files.
        Assert.Equal(new FactRestoreDto(1, 6, 0, 6, 0, 0), await (await again.PostAsync("/facts/restore", null)).Content.ReadFromJsonAsync<FactRestoreDto>());
        Assert.Equal(6, Directory.GetFiles(factsDir).SelectMany(File.ReadAllLines).Count());

        // The archive is scanned afterwards: the facts are on the right pictures, found by content hash.
        await second.ScanAsync("faces");
        var lisaNow = await AssetIdAsync(second, "faces/mona-lisa.jpg");
        var current = (await again.GetFromJsonAsync<List<FactDto>>($"/assets/{lisaNow}/facts"))!;
        Assert.Equal(["face yes", "person yes Lisa"], current.Select(f => $"{f.Kind} {f.Answer} {f.Person?.Name}".Trim()));
        await using var check = new NpgsqlConnection(second.ConnectionString);
        Assert.Equal(("photo", lisaSha), await check.QuerySingleAsync<(string, string)>($"select media_type, sha256 from asset where id = {lisaNow}"));
        Assert.Equal(3, await check.ExecuteScalarAsync<int>("select count(*)::int from asset"));
    }

    [Fact]
    public async Task A_facts_file_that_could_not_be_written_is_made_up_for_at_the_next_fact()
    {
        await using var app = await MosaicApp.StartAsync(postgres);
        await app.ScanAsync("faces");
        var client = app.CreateClient();
        var asset = await AssetIdAsync(app, "faces/mona-lisa.jpg");

        File.SetUnixFileMode(app.FactsDir, UnixFileMode.UserRead | UnixFileMode.UserExecute);   // no writing here
        try
        {
            // The fact itself is safe in the database, and the person at the screen is not stopped.
            var first = await AddAsync(client, new CreateFactRequest(asset, "face", "yes", Here));
            Assert.Empty(Directory.GetFiles(app.FactsDir));
            Assert.Single((await client.GetFromJsonAsync<List<FactDto>>($"/assets/{asset}/facts"))!);
        }
        finally
        {
            File.SetUnixFileMode(app.FactsDir, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        await AddAsync(client, new CreateFactRequest(asset, "face", "no", new RegionDto([0.6, 0.6, 0.1, 0.1])));
        Assert.Equal(2, FileLines(app).Count);
    }
}
