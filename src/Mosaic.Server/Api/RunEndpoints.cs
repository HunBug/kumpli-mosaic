using System.Text.Json;
using Dapper;
using Mosaic.Contracts;
using Mosaic.Core;
using Mosaic.Server.Facts;
using Mosaic.Server.Runs;
using Npgsql;

namespace Mosaic.Server.Api;

public static class RunEndpoints
{
    private static readonly JsonSerializerOptions Json = JsonSerializerOptions.Web;

    private sealed record RunRow(
        long Id, string Tool, string ToolVersion, long SampleId, string SampleName, string Kind, bool Stopped, DateTime CreatedAt,
        int Total, int Waiting, int Working, int Done, int Failed, int Findings, double? AverageMs, string Settings, string? Note)
    {
        public RunDto ToDto() => new(Id, Tool, ToolVersion, SampleId, SampleName, Kind,
            Stopped && Waiting + Working > 0 ? RunState.Stopped
                : Waiting + Working > 0 ? RunState.Running
                : Failed > 0 ? RunState.DoneWithFailures : RunState.Done,
            CreatedAt, Total, Waiting, Working, Done, Failed, Findings, AverageMs, JsonDocument.Parse(Settings).RootElement, Note);
    }

    /// <summary>One place a run found in a picture. <c>Side</c> only when two runs are held against each other.</summary>
    private sealed record Place(long? FindingId, RegionDto Region, double? Score, string? Side = null);

    /// <summary>"Who is this?": a named face at most this far (cosine distance) makes its person a guess.</summary>
    private const double NearEnough = 0.75;

    private static Box BoxOf(RegionDto region) => Box.FromArray(region.Box)!.Value;

    /// <summary>
    /// The places of one picture with what a person has said about each. The found places come first, in the
    /// order given; after them the places a person confirmed that are not among them (missed ones).
    /// </summary>
    private static List<ReviewItemDto> HeldAgainstFacts(AssetDto asset, IReadOnlyList<Place> found, ILookup<(long AssetId, string Kind), FactDto> current, string what)
    {
        var judged = current[(asset.Id, what)].ToList();
        var match = BoxMatching.Match([.. found.Select(f => BoxOf(f.Region))], [.. judged.Select(f => BoxOf(f.Region!))]);
        var judgement = match.Pairs.ToDictionary(pair => pair.First, pair => judged[pair.Second]);
        // A place a person confirmed that nothing was found on: it was missed.
        var missed = match.OnlySecond.Select(i => judged[i]).Where(f => f.Answer == FactAnswer.Yes).ToList();

        var places = found.Select((f, i) => (Place: f, Judgement: judgement.GetValueOrDefault(i)))
            .Concat(missed.Select(f => (Place: new Place(null, f.Region!, null), Judgement: (FactDto?)f))).ToList();
        var named = what == FactKind.Face ? current[(asset.Id, FactKind.Person)].Where(f => f.Answer == FactAnswer.Yes).ToList() : [];
        var who = BoxMatching.Match([.. places.Select(p => BoxOf(p.Place.Region))], [.. named.Select(f => BoxOf(f.Region!))])
            .Pairs.ToDictionary(pair => pair.First, pair => named[pair.Second]);
        // "Not they": there can be several for one place, so each goes to the place it covers best.
        var not = new Dictionary<int, List<PersonDto>>();
        if (what == FactKind.Face && places.Count > 0)
            foreach (var fact in current[(asset.Id, FactKind.Person)].Where(f => f.Answer == FactAnswer.No && f.Person is not null && f.Region?.Box is { Count: 4 }))
            {
                var box = BoxOf(fact.Region!);
                var best = places.Select((p, i) => (Index: i, Overlap: BoxOf(p.Place.Region).Overlap(box))).MaxBy(p => p.Overlap);
                if (best.Overlap < BoxMatching.DefaultOverlap) continue;
                if (!not.TryGetValue(best.Index, out var list)) not[best.Index] = list = [];
                if (list.All(p => p.Id != fact.Person!.Id)) list.Add(fact.Person!);
            }
        return [.. places.Select((p, i) => new ReviewItemDto(p.Place.FindingId, asset, p.Place.Region, p.Place.Score, p.Judgement, who.GetValueOrDefault(i), p.Place.Side,
            NotPersons: not.GetValueOrDefault(i)))];
    }

    private sealed record Found(long Id, long RunId, long AssetId, double? Score, RegionDto Region);

    private sealed record PairedAsset(AssetDto Asset, IReadOnlyList<Found> First, IReadOnlyList<Found> Second, BoxMatch Match);

    /// <summary>Two runs on the files both have finished, with their boxes paired by the one rule.</summary>
    private static async Task<(Dictionary<long, RunRow> Runs, List<PairedAsset> Assets)> PairAsync(
        NpgsqlConnection conn, long first, long second, string what, double bar, CancellationToken ct)
    {
        var runs = (await conn.QueryAsync<RunRow>(new CommandDefinition(
            RunSelect + " where r.id in (@first, @second)", new { first, second }, cancellationToken: ct))).ToDictionary(r => r.Id);
        if (runs.Count != 2) return (runs, []);

        var assets = await conn.QueryAsync<AssetDto>(new CommandDefinition($"""
            select {Endpoints.AssetColumns}
              from run_item x join run_item y on y.asset_id = x.asset_id
              join asset a on a.id = x.asset_id {Endpoints.BestDateJoin}
             where x.run_id = @first and y.run_id = @second and x.state = 'done' and y.state = 'done'
             order by a.id
            """, new { first, second }, cancellationToken: ct));
        var findings = (await conn.QueryAsync<(long Id, long RunId, long AssetId, string Region, double? Score)>(new CommandDefinition("""
            select id, run_id, asset_id, region::text, score::float8 from finding
             where run_id in (@first, @second) and kind = @what and region ? 'box'
             order by id
            """, new { first, second, what }, cancellationToken: ct)))
            .Select(f => new Found(f.Id, f.RunId, f.AssetId, f.Score, JsonSerializer.Deserialize<RegionDto>(f.Region, Json)!))
            .Where(f => Box.FromArray(f.Region.Box) is not null)
            .ToLookup(f => (f.RunId, f.AssetId));

        var paired = new List<PairedAsset>();
        foreach (var asset in assets)
        {
            var a = findings[(first, asset.Id)].ToList();
            var b = findings[(second, asset.Id)].ToList();
            paired.Add(new PairedAsset(asset, a, b, BoxMatching.Match([.. a.Select(f => BoxOf(f.Region))], [.. b.Select(f => BoxOf(f.Region))], bar)));
        }
        return (runs, paired);
    }

    /// <summary>The boxes of a paired picture as places: what both found (as the first drew it), then only the first, then only the second.</summary>
    private static List<Place> Places(PairedAsset p) =>
    [
        .. p.Match.Pairs.Select(pair => new Place(p.First[pair.First].Id, p.First[pair.First].Region, p.First[pair.First].Score, ComparedSide.Both)),
        .. p.Match.OnlyFirst.Select(i => new Place(p.First[i].Id, p.First[i].Region, p.First[i].Score, ComparedSide.First)),
        .. p.Match.OnlySecond.Select(i => new Place(p.Second[i].Id, p.Second[i].Region, p.Second[i].Score, ComparedSide.Second)),
    ];

    private static async Task<ILookup<(long AssetId, string Kind), FactDto>> FactsWithBoxesAsync(FactStore facts, IEnumerable<long> assetIds, CancellationToken ct) =>
        (await facts.CurrentForAssetsAsync([.. assetIds], ct)).Where(f => Box.FromArray(f.Region?.Box) is not null).ToLookup(f => (f.AssetId, f.Kind));

    /// <summary>How far apart two faces of one person usually are at most, per embedding model. Starting
    /// values, not tuned on our photos: 0.5 is what Immich uses for ArcFace; SFace spreads wider.</summary>
    private static double UsualDistance(string model) => model.StartsWith("sface", StringComparison.Ordinal) ? 0.6 : 0.5;

    /// <summary>finding of the source run -> its group, for one grouping run.</summary>
    private static async Task<Dictionary<long, int>> GroupsAsync(NpgsqlConnection conn, long groupRun, CancellationToken ct) =>
        (await conn.QueryAsync<(long Finding, int Group)>(new CommandDefinition("""
            select (data->>'finding')::bigint, (data->>'group')::int from finding where run_id = @groupRun and kind = 'group'
            """, new { groupRun }, cancellationToken: ct))).ToDictionary(g => g.Finding, g => g.Group);

    /// <summary>The groupings of a run with their numbers: sizes, and how they did on the faces a person has named.</summary>
    private static async Task<List<GroupingDto>> GroupingsAsync(NpgsqlConnection conn, long sourceRun, CancellationToken ct)
    {
        var runs = (await conn.QueryAsync<RunRow>(new CommandDefinition(
            RunSelect + " where r.tool = @tool and (r.settings->>'sourceRun')::bigint = @sourceRun order by r.id desc",
            new { sourceRun, tool = BuiltInTool.GroupFaces }, cancellationToken: ct))).ToList();
        if (runs.Count == 0) return [];
        // The named faces of the source run: findings whose place a person fact covers exactly.
        var named = (await conn.QueryAsync<(long Finding, long Person)>(new CommandDefinition("""
            select f.id, k.person_id from finding f
              join fact k on k.asset_id = f.asset_id and k.kind = 'person' and k.answer = 'yes' and k.region = f.region
                   and not exists (select 1 from fact n where n.replaces = k.id)
             where f.run_id = @sourceRun and f.kind = 'face' order by f.id
            """, new { sourceRun }, cancellationToken: ct))).DistinctBy(n => n.Finding).ToList();
        var result = new List<GroupingDto>();
        foreach (var run in runs)
        {
            var groups = await GroupsAsync(conn, run.Id, ct);
            var settings = JsonDocument.Parse(run.Settings).RootElement;
            double Number(string name) => settings.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number ? value.GetDouble() : 0;
            var sizes = groups.Values.GroupBy(g => g).Select(g => g.Count()).ToList();
            var score = Grouping.Score([.. named.Select(n => groups.GetValueOrDefault(n.Finding, Grouping.Alone))], [.. named.Select(n => n.Person)]);
            result.Add(new GroupingDto(run.ToDto(), sourceRun, settings.TryGetProperty("model", out var model) ? model.GetString() ?? "" : "",
                Number("maxDistance"), (int)Number("minFaces"), (int)Number("faces"), sizes.Count, groups.Count, sizes.Count == 0 ? 0 : sizes.Max(),
                run.ToolVersion, Number("minSize"), score.Right, score.WronglyJoined, score.WronglySplit));
        }
        return result;
    }

    private const string RunSelect = """
        select r.id as Id, r.tool as Tool, r.tool_version as ToolVersion, r.sample_id as SampleId, s.name as SampleName,
               r.kind as Kind, r.stopped as Stopped, r.created_at as CreatedAt,
               c.total as Total, c.waiting as Waiting, c.working as Working, c.done as Done, c.failed as Failed,
               (select count(*)::int from finding f where f.run_id = r.id) as Findings,
               c.average_ms as AverageMs, r.settings::text as Settings, r.note as Note
          from run r join sample s on s.id = r.sample_id
          join lateral (
               select count(*)::int as total,
                      (count(*) filter (where state = 'waiting'))::int as waiting,
                      (count(*) filter (where state = 'working'))::int as working,
                      (count(*) filter (where state = 'done'))::int as done,
                      (count(*) filter (where state = 'failed'))::int as failed,
                      (avg(duration_ms) filter (where state = 'done'))::float8 as average_ms
                 from run_item where run_id = r.id) c on true
        """;

    private sealed record RunnerRow(long Id, string Name, string Trust, bool Paused, DateTime LastSeenAt, string Tools, int ItemsInHand);

    private sealed record FindingRow(long Id, long RunId, long AssetId, string Kind, string? Region, double? Score, string Data, string? EmbeddingModel);

    public static void MapRuns(this WebApplication app)
    {
        // ---- runners and what they can do ----

        app.MapPost("/runners/hello", async (RunnerHelloRequest request, WorkQueue queue, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(request.Name)) return Endpoints.Problem(400, "A runner needs a name.");
            return Results.Ok(new { id = await queue.HelloAsync(request, ct) });
        });

        app.MapGet("/runners", async (NpgsqlDataSource db, CancellationToken ct) =>
        {
            await using var conn = await db.OpenConnectionAsync(ct);
            var rows = await conn.QueryAsync<RunnerRow>(new CommandDefinition("""
                select r.id as Id, r.name as Name, r.trust as Trust, r.paused as Paused, r.last_seen_at as LastSeenAt, r.tools::text as Tools,
                       (select count(*)::int from run_item i where i.runner_id = r.id and i.state = 'working') as ItemsInHand
                  from runner r order by r.name
                """, cancellationToken: ct));
            return rows.Select(r => new RunnerDto(r.Id, r.Name, r.Trust, r.Paused, r.LastSeenAt,
                JsonSerializer.Deserialize<List<ToolInfo>>(r.Tools, Json) ?? [], r.ItemsInHand));
        });

        app.MapPost("/runners/{id:long}/{action:regex(^(pause|resume)$)}", async (long id, string action, NpgsqlDataSource db, CancellationToken ct) =>
        {
            await using var conn = await db.OpenConnectionAsync(ct);
            var changed = await conn.ExecuteAsync(new CommandDefinition(
                "update runner set paused = @paused where id = @id", new { id, paused = action == "pause" }, cancellationToken: ct));
            return changed == 0 ? Endpoints.Problem(404, "No such runner.") : Results.NoContent();
        });

        app.MapGet("/tools", async (NpgsqlDataSource db, CancellationToken ct) =>
        {
            await using var conn = await db.OpenConnectionAsync(ct);
            var rows = await conn.QueryAsync<(string Name, string Version, string Reads, string Finds, int GpuMemoryMb)>(new CommandDefinition(
                "select name, version, reads::text, finds::text, gpu_memory_mb from tool order by name, first_seen_at desc", cancellationToken: ct));
            return rows.Select(t => new ToolInfo(t.Name, t.Version,
                JsonSerializer.Deserialize<List<string>>(t.Reads, Json) ?? [], JsonSerializer.Deserialize<List<string>>(t.Finds, Json) ?? [], t.GpuMemoryMb));
        });

        // ---- runs ----

        app.MapPost("/runs", async (CreateRunRequest request, NpgsqlDataSource db, CancellationToken ct) =>
        {
            if (request.Settings is { ValueKind: not (JsonValueKind.Object or JsonValueKind.Null or JsonValueKind.Undefined) })
                return Endpoints.Problem(400, "Settings must be a JSON object.");
            await using var conn = await db.OpenConnectionAsync(ct);
            await using var tx = await conn.BeginTransactionAsync(ct);

            // The newest version a runner has told us about, unless one is asked for.
            var tool = await conn.QuerySingleOrDefaultAsync<(string Version, string Reads)?>(new CommandDefinition("""
                select version, reads::text from tool
                 where name = @Tool and (@ToolVersion::text is null or version = @ToolVersion)
                 order by first_seen_at desc limit 1
                """, new { request.Tool, request.ToolVersion }, tx, cancellationToken: ct));
            if (tool is not { } known)
                return Endpoints.Problem(400, "No runner has offered this tool (in this version) yet. Start a worker that has it.");
            if (!await conn.ExecuteScalarAsync<bool>(new CommandDefinition(
                    "select exists (select 1 from sample where id = @SampleId)", new { request.SampleId }, tx, cancellationToken: ct)))
                return Endpoints.Problem(400, "No such sample.");

            var runId = await conn.ExecuteScalarAsync<long>(new CommandDefinition("""
                insert into run (tool, tool_version, settings, sample_id, note)
                values (@Tool, @version, @settings::jsonb, @SampleId, @Note) returning id
                """, new
                {
                    request.Tool, version = known.Version, request.SampleId, request.Note,
                    settings = request.Settings is { ValueKind: JsonValueKind.Object } s ? s.GetRawText() : "{}",
                }, tx, cancellationToken: ct));
            // Only the assets the tool can read become items.
            var items = await conn.ExecuteAsync(new CommandDefinition("""
                insert into run_item (run_id, asset_id)
                select @runId, sa.asset_id from sample_asset sa join asset a on a.id = sa.asset_id
                 where sa.sample_id = @SampleId and @reads::jsonb ? a.media_type
                """, new { runId, request.SampleId, reads = known.Reads }, tx, cancellationToken: ct));
            if (items == 0) return Endpoints.Problem(400, "This sample holds nothing this tool can read.");
            await tx.CommitAsync(ct);

            var run = await conn.QuerySingleAsync<RunRow>(new CommandDefinition(
                RunSelect + " where r.id = @runId", new { runId }, cancellationToken: ct));
            return Results.Created($"/runs/{runId}", run.ToDto());
        });

        app.MapGet("/runs", async (NpgsqlDataSource db, CancellationToken ct) =>
        {
            await using var conn = await db.OpenConnectionAsync(ct);
            var rows = await conn.QueryAsync<RunRow>(new CommandDefinition(RunSelect + " order by r.id desc", cancellationToken: ct));
            return rows.Select(r => r.ToDto());
        });

        app.MapGet("/runs/{id:long}", async (long id, NpgsqlDataSource db, CancellationToken ct) =>
        {
            await using var conn = await db.OpenConnectionAsync(ct);
            var run = await conn.QuerySingleOrDefaultAsync<RunRow>(new CommandDefinition(
                RunSelect + " where r.id = @id", new { id }, cancellationToken: ct));
            return run is null ? Endpoints.Problem(404, "No such run.") : Results.Ok(run.ToDto());
        });

        app.MapPost("/runs/{id:long}/{action:regex(^(stop|resume)$)}", async (long id, string action, NpgsqlDataSource db, CancellationToken ct) =>
        {
            await using var conn = await db.OpenConnectionAsync(ct);
            var changed = await conn.ExecuteAsync(new CommandDefinition(
                "update run set stopped = @stopped where id = @id", new { id, stopped = action == "stop" }, cancellationToken: ct));
            return changed == 0 ? Endpoints.Problem(404, "No such run.") : Results.NoContent();
        });

        app.MapPost("/runs/{id:long}/retry-failed", async (long id, NpgsqlDataSource db, CancellationToken ct) =>
        {
            await using var conn = await db.OpenConnectionAsync(ct);
            var again = await conn.ExecuteAsync(new CommandDefinition("""
                update run_item set state = 'waiting', attempts = 0, error = null, runner_id = null, finished_at = null
                 where run_id = @id and state = 'failed'
                """, new { id }, cancellationToken: ct));
            return Results.Ok(new { again });
        });

        // Deleting a run takes its findings with it, and nothing else. Facts are not touched by this.
        app.MapDelete("/runs/{id:long}", async (long id, NpgsqlDataSource db, CancellationToken ct) =>
        {
            await using var conn = await db.OpenConnectionAsync(ct);
            if (await conn.ExecuteScalarAsync<bool>(new CommandDefinition(
                    "select exists (select 1 from run where id = @id and kind = 'promoted')", new { id }, cancellationToken: ct)))
                return Endpoints.Problem(409, "This run is the one the views use. Take that away from it first.");
            // Groupings of a run are about its findings: they go with it.
            await conn.ExecuteAsync(new CommandDefinition(
                "delete from run where tool = @tool and (settings->>'sourceRun')::bigint = @id", new { id, tool = BuiltInTool.GroupFaces }, cancellationToken: ct));
            var deleted = await conn.ExecuteAsync(new CommandDefinition("delete from run where id = @id", new { id }, cancellationToken: ct));
            return deleted == 0 ? Endpoints.Problem(404, "No such run.") : Results.NoContent();
        });

        // "Use this run in the views": one run per kind of finding. Another run that finds the same kind steps back.
        app.MapPost("/runs/{id:long}/promote", async (long id, NpgsqlDataSource db, CancellationToken ct) =>
        {
            await using var conn = await db.OpenConnectionAsync(ct);
            await using var tx = await conn.BeginTransactionAsync(ct);
            var run = await conn.QuerySingleOrDefaultAsync<(string Tool, long Waiting)?>(new CommandDefinition("""
                select tool, (select count(*) from run_item i where i.run_id = r.id and i.state in ('waiting', 'working')) from run r where id = @id
                """, new { id }, tx, cancellationToken: ct));
            if (run is not { } found) return Endpoints.Problem(404, "No such run.");
            if (found.Tool == BuiltInTool.GroupFaces) return Endpoints.Problem(400, "A grouping cannot be the run the views use. Pick the run with the faces.");
            await conn.ExecuteAsync(new CommandDefinition("""
                update run o set kind = 'experiment'
                 where o.kind = 'promoted' and o.id <> @id
                   and exists (select 1 from finding a where a.run_id = o.id and a.kind in (select distinct kind from finding where run_id = @id))
                """, new { id }, tx, cancellationToken: ct));
            await conn.ExecuteAsync(new CommandDefinition("update run set kind = 'promoted' where id = @id", new { id }, tx, cancellationToken: ct));
            await tx.CommitAsync(ct);
            return Results.Ok((await conn.QuerySingleAsync<RunRow>(new CommandDefinition(RunSelect + " where r.id = @id", new { id }, cancellationToken: ct))).ToDto());
        });

        app.MapPost("/runs/{id:long}/demote", async (long id, NpgsqlDataSource db, CancellationToken ct) =>
        {
            await using var conn = await db.OpenConnectionAsync(ct);
            var changed = await conn.ExecuteAsync(new CommandDefinition("update run set kind = 'experiment' where id = @id", new { id }, cancellationToken: ct));
            return changed == 0 ? Endpoints.Problem(404, "No such run.")
                : Results.Ok((await conn.QuerySingleAsync<RunRow>(new CommandDefinition(RunSelect + " where r.id = @id", new { id }, cancellationToken: ct))).ToDto());
        });

        // What the views show in one picture: what a person said always comes first; where nobody said
        // anything, the guesses of the run the views use. What a person rejected or ignored is not shown.
        app.MapGet("/assets/{id:long}/seen", async (long id, string? kind, NpgsqlDataSource db, FactStore facts, CancellationToken ct) =>
        {
            var what = string.IsNullOrWhiteSpace(kind) ? FactKind.Face : kind.Trim();
            await using var conn = await db.OpenConnectionAsync(ct);
            var asset = await conn.QuerySingleOrDefaultAsync<AssetDto>(new CommandDefinition($"""
                select {Endpoints.AssetColumns} from asset a {Endpoints.BestDateJoin} where a.id = @id
                """, new { id }, cancellationToken: ct));
            if (asset is null) return Endpoints.Problem(404, "No such asset.");
            var found = (await conn.QueryAsync<(long Id, string Region, double? Score)>(new CommandDefinition("""
                select f.id, f.region::text, f.score::float8 from finding f
                 where f.asset_id = @id and f.kind = @what and f.region ? 'box'
                   and f.run_id = (select max(r.id) from run r join run_item i on i.run_id = r.id and i.asset_id = @id and i.state = 'done'
                                    where r.kind = 'promoted' and exists (select 1 from finding x where x.run_id = r.id and x.kind = @what))
                 order by f.id
                """, new { id, what }, cancellationToken: ct)))
                .Select(f => new Place(f.Id, JsonSerializer.Deserialize<RegionDto>(f.Region, Json)!, f.Score))
                .Where(place => Box.FromArray(place.Region.Box) is not null).ToList();
            var current = await FactsWithBoxesAsync(facts, [id], ct);
            return Results.Ok(HeldAgainstFacts(asset, found, current, what)
                .Where(item => item.Judgement?.Answer is not (FactAnswer.No or FactAnswer.Ignore)).ToList());
        });

        app.MapGet("/runs/{id:long}/items", async (long id, string? state, NpgsqlDataSource db, CancellationToken ct) =>
        {
            await using var conn = await db.OpenConnectionAsync(ct);
            return await conn.QueryAsync<RunItemDto>(new CommandDefinition("""
                select i.asset_id as AssetId, i.state as State, i.attempts as Attempts, r.name as Runner,
                       i.duration_ms as DurationMs, i.error as Error
                  from run_item i left join runner r on r.id = i.runner_id
                 where i.run_id = @id and (@state::text is null or i.state = @state)
                 order by i.asset_id
                """, new { id, state }, cancellationToken: ct));
        });

        app.MapGet("/runs/{id:long}/findings", async (long id, long? assetId, NpgsqlDataSource db, CancellationToken ct) =>
        {
            await using var conn = await db.OpenConnectionAsync(ct);
            var rows = await conn.QueryAsync<FindingRow>(new CommandDefinition("""
                select id as Id, run_id as RunId, asset_id as AssetId, kind as Kind, region::text as Region,
                       score::float8 as Score, data::text as Data,
                       (select e.model from finding_embedding e where e.finding_id = finding.id) as EmbeddingModel
                  from finding where run_id = @id and (@assetId::bigint is null or asset_id = @assetId)
                 order by asset_id, id
                """, new { id, assetId }, cancellationToken: ct));
            return rows.Select(f => new StoredFindingDto(f.Id, f.RunId, f.AssetId, f.Kind,
                f.Region is null ? null : JsonSerializer.Deserialize<RegionDto>(f.Region, Json), f.Score, JsonDocument.Parse(f.Data).RootElement, f.EmbeddingModel));
        });

        // What a run found of one kind, each with what a person already said about that place, plus the
        // places a person marked that the run did not find. The Verify place works from this.
        // A big run is asked for in pages: what to show, in which order, from which size, and how many. The
        // numbers of the whole run come with every page. Asked without any of that, everything comes, as before.
        app.MapGet("/runs/{id:long}/review", async (long id, string? kind, long? grouping, long? against, string? show, string? order,
            double? minSize, long? person, int? group, int? limit, int? offset, NpgsqlDataSource db, FactStore facts, CancellationToken ct) =>
        {
            if (show is not (null or ReviewShow.ToDo or ReviewShow.Judged or ReviewShow.All or ReviewShow.Unnamed))
                return Endpoints.Problem(400, "show must be todo, judged, all or unnamed.");
            if (order is not (null or ReviewOrder.Certain or ReviewOrder.Photo or ReviewOrder.Group or ReviewOrder.Largest or ReviewOrder.Folder))
                return Endpoints.Problem(400, "order must be certain, photo, group, largest or folder.");
            if (limit is <= 0 || offset is < 0) return Endpoints.Problem(400, "limit must be above 0 and offset 0 or more.");
            var what = string.IsNullOrWhiteSpace(kind) ? FactKind.Face : kind.Trim();
            await using var conn = await db.OpenConnectionAsync(ct);
            var run = await conn.QuerySingleOrDefaultAsync<RunRow>(new CommandDefinition(
                RunSelect + " where r.id = @id", new { id }, cancellationToken: ct));
            if (run is null) return Endpoints.Problem(404, "No such run.");

            var assets = (await conn.QueryAsync<AssetDto>(new CommandDefinition($"""
                select {Endpoints.AssetColumns}
                  from run_item i join asset a on a.id = i.asset_id {Endpoints.BestDateJoin}
                 where i.run_id = @id and i.state = 'done'
                """, new { id }, cancellationToken: ct))).ToDictionary(a => a.Id);
            var findings = (await conn.QueryAsync<(long Id, long AssetId, string Region, double? Score)>(new CommandDefinition("""
                select id, asset_id, region::text, score::float8 from finding
                 where run_id = @id and kind = @what and region ? 'box' order by id
                """, new { id, what }, cancellationToken: ct)))
                .Select(f => (f.Id, f.AssetId, f.Score, Region: JsonSerializer.Deserialize<RegionDto>(f.Region, Json)!))
                .Where(f => Box.FromArray(f.Region.Box) is not null && assets.ContainsKey(f.AssetId))
                .ToLookup(f => f.AssetId);
            var current = await FactsWithBoxesAsync(facts, assets.Keys, ct);
            var items = new List<ReviewItemDto>();
            foreach (var asset in assets.Values)
                items.AddRange(HeldAgainstFacts(asset, [.. findings[asset.Id].Select(f => new Place(f.Id, f.Region, f.Score))], current, what));
            // The grouping asked for, or the newest of this run: each face then carries its group.
            var groupRun = await conn.QuerySingleOrDefaultAsync<long?>(new CommandDefinition("""
                select max(id) from run where tool = @tool and (settings->>'sourceRun')::bigint = @id and (@grouping::bigint is null or id = @grouping)
                """, new { id, tool = BuiltInTool.GroupFaces, grouping }, cancellationToken: ct));
            if (groupRun is { } chosen)
            {
                var groups = await GroupsAsync(conn, chosen, ct);
                items = [.. items.Select(item => item.FindingId is { } finding && groups.TryGetValue(finding, out var g) ? item with { Group = g } : item)];
                // Held against another grouping of the same run: where the two put a face differently.
                if (against is { } other && other != chosen)
                {
                    var others = await GroupsAsync(conn, other, ct);
                    var faces = items.Where(item => item.FindingId is not null).ToList();
                    var differs = Grouping.Differs(
                        [.. faces.Select(item => item.Group ?? Grouping.Alone)],
                        [.. faces.Select(item => others.GetValueOrDefault(item.FindingId!.Value, Grouping.Alone))]);
                    var differing = faces.Where((_, i) => differs[i]).Select(item => item.FindingId!.Value).ToHashSet();
                    items = [.. items.Select(item => item.FindingId is { } finding && differing.Contains(finding) ? item with { GroupDiffers = true } : item)];
                }
            }
            // The numbers of the run, over everything large enough; then the filters, the order and the page.
            static double Size(ReviewItemDto item) => Math.Max(item.Region.Box![2], item.Region.Box[3]);
            var all = items.Count;
            if (minSize is > 0) items = [.. items.Where(item => Size(item) >= minSize)];
            var counts = new ReviewCountsDto(items.Count,
                items.Count(item => item.Judgement?.Answer == FactAnswer.Yes), items.Count(item => item.Judgement?.Answer == FactAnswer.No),
                items.Count(item => item.Judgement?.Answer == FactAnswer.Ignore), items.Count(item => item.Person is not null),
                items.Count(item => item.FindingId is null), all - items.Count);
            IEnumerable<ReviewItemDto> wanted = items;
            if (person is { } who) wanted = wanted.Where(item => item.Person?.Person?.Id == who);
            else wanted = show switch
            {
                ReviewShow.ToDo => wanted.Where(item => item.Judgement is null),
                ReviewShow.Judged => wanted.Where(item => item.Judgement is not null),
                ReviewShow.Unnamed => wanted.Where(item => item.Person is null && item.Judgement?.Answer is not (FactAnswer.No or FactAnswer.Ignore)),
                _ => wanted,
            };
            if (group is { } g) wanted = wanted.Where(item => item.Group == g);
            wanted = order switch
            {
                ReviewOrder.Certain => wanted.OrderBy(item => item.Score ?? double.MaxValue).ThenBy(item => item.Asset.Id).ThenBy(item => item.FindingId),
                ReviewOrder.Largest => wanted.OrderByDescending(Size).ThenBy(item => item.Asset.Id).ThenBy(item => item.FindingId),
                ReviewOrder.Group => wanted.OrderBy(item => item.Group ?? int.MaxValue).ThenByDescending(Size).ThenBy(item => item.Asset.Id).ThenBy(item => item.FindingId),
                ReviewOrder.Folder => wanted.OrderBy(item => item.Group ?? int.MaxValue).ThenBy(item => item.Asset.Folder, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(item => item.Asset.FileName, StringComparer.OrdinalIgnoreCase).ThenBy(item => item.Region.Box![0]),
                ReviewOrder.Photo => wanted.OrderBy(item => item.Asset.Id).ThenBy(item => item.Region.Box![0]).ThenBy(item => item.Region.Box![1]),
                _ => wanted,
            };
            var list = wanted.ToList();
            var page = limit is null && offset is null ? list : [.. list.Skip(offset ?? 0).Take(limit ?? int.MaxValue)];
            return Results.Ok(new RunReviewDto(run.ToDto(), what, page, GroupRun: groupRun, Total: list.Count, Counts: counts));
        });

        // "Where else is this person?" The faces of a run that look like the named faces of one person, the
        // likeliest first. The other way round of "who is this?", with the same rule: same model only, and a
        // named face is a finding whose place a person fact covers exactly. Faces that are named already or
        // said not to be this person are left to the caller, who has them. A guess, never written anywhere.
        app.MapGet("/runs/{id:long}/looks-like/{person:long}", async (long id, long person, double? maxDistance, NpgsqlDataSource db, CancellationToken ct) =>
        {
            await using var conn = await db.OpenConnectionAsync(ct);
            var rows = await conn.QueryAsync<(long FindingId, double Distance)>(new CommandDefinition("""
                with named as (
                    select e.finding_id, e.model, e.dims, e.embedding
                      from fact k
                      join finding f on f.asset_id = k.asset_id and f.region = k.region
                      join finding_embedding e on e.finding_id = f.id
                     where k.kind = 'person' and k.answer = 'yes' and k.person_id = @person
                       and not exists (select 1 from fact n where n.replaces = k.id))
                select t.finding_id, min(n.embedding <=> t.embedding)::float8
                  from finding ft
                  join finding_embedding t on t.finding_id = ft.id
                  join named n on n.model = t.model and n.dims = t.dims and n.finding_id <> t.finding_id
                 where ft.run_id = @id
                 group by t.finding_id
                having min(n.embedding <=> t.embedding) <= @bar
                 order by 2, 1
                """, new { id, person, bar = maxDistance ?? NearEnough }, cancellationToken: ct));
            return rows.Select(r => new LooksLikeDto(r.FindingId, Math.Round(r.Distance, 4)));
        });

        // The same for every person at once, as numbers: how many faces of the run look like each person and
        // still wait. Not counted: faces that have a name, that are said not to be that person, or that are
        // said to be no face or to be ignored. One question, so a picker can show the numbers without asking
        // person by person.
        app.MapGet("/runs/{id:long}/looks-like", async (long id, double? maxDistance, double? minSize, NpgsqlDataSource db, CancellationToken ct) =>
        {
            await using var conn = await db.OpenConnectionAsync(ct);
            const string live = "k.answer <> 'withdrawn' and not exists (select 1 from fact n where n.replaces = k.id)";
            // The named faces, of every person.
            var named = (await conn.QueryAsync<(long Person, string Model, string Vector)>(new CommandDefinition($"""
                select k.person_id, e.model, e.embedding::text
                  from fact k
                  join finding f on f.asset_id = k.asset_id and f.region = k.region
                  join finding_embedding e on e.finding_id = f.id
                 where k.kind = 'person' and k.answer = 'yes' and {live}
                """, cancellationToken: ct))).DistinctBy(n => (n.Person, n.Vector)).ToList();
            if (named.Count == 0) return Results.Ok(Array.Empty<OpenCountDto>());
            // The faces of the run that still wait: no name, not said to be no face or to be ignored.
            var open = (await conn.QueryAsync<(long Id, string Model, string Vector)>(new CommandDefinition($"""
                select ft.id, t.model, t.embedding::text
                  from finding ft join finding_embedding t on t.finding_id = ft.id
                 where ft.run_id = @id and ft.kind = 'face'
                   and greatest((ft.region->'box'->>2)::float8, (ft.region->'box'->>3)::float8) >= @minSize
                   and not exists (select 1 from fact k where k.asset_id = ft.asset_id and k.region = ft.region and {live}
                                      and (k.kind = 'person' and k.answer = 'yes' or k.kind = 'face' and k.answer in ('no', 'ignore')))
                """, new { id, minSize = minSize ?? 0 }, cancellationToken: ct))).ToList();
            var notThey = (await conn.QueryAsync<(long Finding, long Person)>(new CommandDefinition($"""
                select ft.id, k.person_id from finding ft
                  join fact k on k.asset_id = ft.asset_id and k.region = ft.region and k.kind = 'person' and k.answer = 'no' and {live}
                 where ft.run_id = @id
                """, new { id }, cancellationToken: ct))).ToHashSet();

            static float[] Parse(string vector) => [.. vector.Trim('[', ']').Split(',').Select(v => float.Parse(v, System.Globalization.CultureInfo.InvariantCulture))];
            var persons = named.Select(n => n.Person).Distinct().ToList();
            var index = persons.Select((p, i) => (p, i)).ToDictionary(pair => pair.p, pair => pair.i);
            var counts = new int[persons.Count];
            // Only vectors of the same model are ever compared.
            foreach (var model in named.Select(n => n.Model).Distinct())
            {
                var theirs = named.Where(n => n.Model == model).ToList();
                var waiting = open.Where(o => o.Model == model).ToList();
                if (waiting.Count == 0) continue;
                var near = Grouping.CountNear([.. waiting.AsParallel().AsOrdered().Select(o => Parse(o.Vector))], [.. theirs.Select(n => Parse(n.Vector))],
                    [.. theirs.Select(n => index[n.Person])], persons.Count, maxDistance ?? NearEnough,
                    notThey.Count == 0 ? null : (o, s) => notThey.Contains((waiting[o].Id, persons[s])));
                for (var s = 0; s < counts.Length; s++) counts[s] += near[s];
            }
            var people = (await conn.QueryAsync<PersonDto>(new CommandDefinition(
                "select id as Id, uid as Uid, name as Name, kind as Kind from person where id = any(@ids) order by name, id",
                new { ids = persons.ToArray() }, cancellationToken: ct))).ToList();
            return Results.Ok(people.Select(p => new OpenCountDto(p, counts[index[p.Id]])).Where(c => c.Open > 0));
        });

        // "Who is this?" For a face a tool found: the persons whose named faces look most like it. A named
        // face is a finding whose place a person fact covers exactly (the fact was made from that finding).
        // Only vectors of the same model are compared. A guess to offer, never written anywhere. A person the
        // face is said not to be is never offered. With a wide maxDistance every named person is listed, the
        // likeliest first; "near" then says which of them are a guess worth offering.
        app.MapGet("/findings/{id:long}/who", async (long id, int? limit, double? maxDistance, NpgsqlDataSource db, CancellationToken ct) =>
        {
            await using var conn = await db.OpenConnectionAsync(ct);
            var rows = await conn.QueryAsync<(long Id, Guid Uid, string Name, string Kind, double Distance, int Faces)>(new CommandDefinition("""
                with named as (
                    select k.person_id, e.finding_id, e.model, e.dims, e.embedding
                      from fact k
                      join finding f on f.asset_id = k.asset_id and f.region = k.region
                      join finding_embedding e on e.finding_id = f.id
                     where k.kind = 'person' and k.answer = 'yes'
                       and not exists (select 1 from fact n where n.replaces = k.id))
                select p.id, p.uid, p.name, p.kind, min(n.embedding <=> t.embedding)::float8, count(*)::int
                  from finding_embedding t
                  join named n on n.model = t.model and n.dims = t.dims and n.finding_id <> t.finding_id
                  join person p on p.id = n.person_id
                 where t.finding_id = @id
                   and not exists (select 1 from finding tf
                                     join fact x on x.asset_id = tf.asset_id and x.kind = 'person' and x.answer = 'no'
                                          and x.person_id = p.id and x.region = tf.region
                                    where tf.id = t.finding_id and not exists (select 1 from fact r where r.replaces = x.id))
                 group by p.id, p.uid, p.name, p.kind
                having min(n.embedding <=> t.embedding) <= @bar
                 order by 5 limit @limit
                """, new { id, limit = Math.Clamp(limit ?? 5, 1, 200), bar = maxDistance ?? NearEnough }, cancellationToken: ct));
            return rows.Select(r => new WhoDto(new PersonDto(r.Id, r.Uid, r.Name, r.Kind), Math.Round(r.Distance, 4), r.Faces, r.Distance <= NearEnough));
        });

        // The tools that are ticked by default when a run is started.
        app.MapGet("/settings/default-tools", async (NpgsqlDataSource db, CancellationToken ct) =>
        {
            await using var conn = await db.OpenConnectionAsync(ct);
            var value = await conn.QuerySingleOrDefaultAsync<string?>(new CommandDefinition(
                "select value::text from setting where key = 'default-tools'", cancellationToken: ct));
            return value is null ? [] : JsonSerializer.Deserialize<List<string>>(value, Json) ?? [];
        });

        app.MapPut("/settings/default-tools", async (List<string> tools, NpgsqlDataSource db, CancellationToken ct) =>
        {
            var names = tools.Where(name => !string.IsNullOrWhiteSpace(name)).Select(name => name.Trim()).Distinct().Order(StringComparer.Ordinal).ToList();
            await using var conn = await db.OpenConnectionAsync(ct);
            await conn.ExecuteAsync(new CommandDefinition("""
                insert into setting (key, value) values ('default-tools', @value::jsonb)
                on conflict (key) do update set value = excluded.value, changed_at = now()
                """, new { value = JsonSerializer.Serialize(names) }, cancellationToken: ct));
            return Results.Ok(names);
        });

        // Groups the faces of a run by their embeddings: "these belong together". The server does it itself
        // (it needs all faces at once, not one file), and stores the result as a run of its own.
        app.MapPost("/runs/{id:long}/group", async (long id, GroupRequest? request, NpgsqlDataSource db, CancellationToken ct) =>
        {
            var minFaces = request?.MinFaces ?? 3;
            var method = string.IsNullOrWhiteSpace(request?.Method) ? GroupMethod.Density : request.Method.Trim();
            if (method is not (GroupMethod.Density or GroupMethod.Whispers))
                return Endpoints.Problem(400, $"The method must be {GroupMethod.Density} or {GroupMethod.Whispers}.");
            var minSize = request?.MinSize ?? 0;
            if (!(minSize >= 0 && minSize < 1)) return Endpoints.Problem(400, "The smallest face must be a part of the photo: 0 or more, below 1.");
            if (minFaces < 2) return Endpoints.Problem(400, "A group needs at least 2 faces.");
            if (request?.MaxDistance is { } asked && !(asked > 0 && asked < 2)) return Endpoints.Problem(400, "The distance must be above 0 and below 2.");

            await using var conn = await db.OpenConnectionAsync(ct);
            var source = await conn.QuerySingleOrDefaultAsync<RunRow>(new CommandDefinition(
                RunSelect + " where r.id = @id", new { id }, cancellationToken: ct));
            if (source is null) return Endpoints.Problem(404, "No such run.");
            if (source.Tool == BuiltInTool.GroupFaces) return Endpoints.Problem(400, "This run is a grouping itself. Group the run with the faces.");

            var faces = (await conn.QueryAsync<(long Id, long AssetId, string Region, string Model, string Vector)>(new CommandDefinition("""
                select f.id, f.asset_id, f.region::text, e.model, e.embedding::text
                  from finding f join finding_embedding e on e.finding_id = f.id
                 where f.run_id = @id and f.kind = 'face' order by f.id
                """, new { id }, cancellationToken: ct))).ToList();
            if (faces.Count == 0) return Endpoints.Problem(400, "This run has no faces with embeddings to group by.");
            // Only vectors of one model are ever compared.
            var model = faces.GroupBy(f => f.Model).OrderByDescending(g => g.Count()).First().Key;
            // Small faces are left out when asked: what a model makes of a dozen pixels groups badly.
            faces = [.. faces.Where(f => f.Model == model && JsonSerializer.Deserialize<RegionDto>(f.Region, Json)?.Box is { Count: 4 } box
                && Math.Max(box[2], box[3]) >= minSize)];
            if (faces.Count == 0) return Endpoints.Problem(400, "No face of this run is as large as asked for.");
            var maxDistance = request?.MaxDistance ?? UsualDistance(model);
            var vectors = faces.Select(f => f.Vector.Trim('[', ']').Split(',')
                .Select(v => float.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray()).ToList();
            var groups = method == GroupMethod.Whispers
                ? Grouping.ByWhispers(vectors, maxDistance, minFaces) : Grouping.ByDensity(vectors, maxDistance, minFaces);

            await using var tx = await conn.BeginTransactionAsync(ct);
            var runId = await conn.ExecuteScalarAsync<long>(new CommandDefinition("""
                insert into run (tool, tool_version, settings, sample_id, note)
                values (@tool, @version, @settings::jsonb, @SampleId, @note) returning id
                """, new
                {
                    tool = BuiltInTool.GroupFaces, version = method, source.SampleId,
                    settings = JsonSerializer.Serialize(new { sourceRun = id, model, maxDistance, minFaces, minSize, faces = faces.Count }),
                    note = $"groups of run #{id} ({source.Tool})",
                }, tx, cancellationToken: ct));
            await conn.ExecuteAsync(new CommandDefinition("""
                insert into run_item (run_id, asset_id, state, finished_at)
                select @runId, asset_id, 'done', now() from run_item where run_id = @id and state = 'done'
                """, new { runId, id }, tx, cancellationToken: ct));
            var grouped = faces.Select((f, i) => (Face: f, Group: groups[i])).Where(pair => pair.Group != Grouping.Alone).ToList();
            await conn.ExecuteAsync(new CommandDefinition("""
                insert into finding (run_id, asset_id, kind, region, data)
                select @runId, asset_id, 'group', region::jsonb, data::jsonb
                  from unnest(@assets, @regions, @data) as t(asset_id, region, data)
                """, new
                {
                    runId,
                    assets = grouped.Select(g => g.Face.AssetId).ToArray(),
                    regions = grouped.Select(g => g.Face.Region).ToArray(),
                    data = grouped.Select(g => JsonSerializer.Serialize(new { group = g.Group, finding = g.Face.Id })).ToArray(),
                }, tx, cancellationToken: ct));
            await tx.CommitAsync(ct);

            return Results.Created($"/runs/{runId}", (await GroupingsAsync(conn, id, ct)).Single(g => g.Run.Id == runId));
        });

        // Every grouping made of a run, the newest first, each with its numbers.
        app.MapGet("/runs/{id:long}/groupings", async (long id, NpgsqlDataSource db, CancellationToken ct) =>
        {
            await using var conn = await db.OpenConnectionAsync(ct);
            return await GroupingsAsync(conn, id, ct);
        });

        // A run in numbers: its findings held against the facts, by the one rule in Mosaic.Core.
        app.MapGet("/runs/{id:long}/score", async (long id, string? kind, double? minOverlap, NpgsqlDataSource db, FactStore facts, CancellationToken ct) =>
        {
            var bar = minOverlap ?? BoxMatching.DefaultOverlap;
            if (!(bar > 0 && bar <= 1)) return Endpoints.Problem(400, "The overlap that counts as the same must be above 0 and at most 1.");
            var what = string.IsNullOrWhiteSpace(kind) ? FactKind.Face : kind.Trim();
            await using var conn = await db.OpenConnectionAsync(ct);
            var run = await conn.QuerySingleOrDefaultAsync<RunRow>(new CommandDefinition(
                RunSelect + " where r.id = @id", new { id }, cancellationToken: ct));
            if (run is null) return Endpoints.Problem(404, "No such run.");

            var assets = (await conn.QueryAsync<AssetDto>(new CommandDefinition($"""
                select {Endpoints.AssetColumns}
                  from run_item i join asset a on a.id = i.asset_id {Endpoints.BestDateJoin}
                 where i.run_id = @id and i.state = 'done' order by a.id
                """, new { id }, cancellationToken: ct))).ToList();
            var findings = (await conn.QueryAsync<(long AssetId, string Region, double? Score)>(new CommandDefinition("""
                select asset_id, region::text, score::float8 from finding
                 where run_id = @id and kind = @what and region ? 'box' order by id
                """, new { id, what }, cancellationToken: ct)))
                .Select(f => (f.AssetId, f.Score, Region: JsonSerializer.Deserialize<RegionDto>(f.Region, Json)!))
                .Where(f => Box.FromArray(f.Region.Box) is not null)
                .ToLookup(f => f.AssetId);
            var current = (await facts.CurrentForAssetsAsync([.. assets.Select(a => a.Id)], ct))
                .Where(f => f.Kind == what && Box.FromArray(f.Region?.Box) is not null).ToLookup(f => f.AssetId);

            var total = BoxScore.Zero;
            var scored = new List<ScoredAssetDto>();
            foreach (var asset in assets)
            {
                var found = findings[asset.Id].ToList();
                var confirmed = current[asset.Id].Where(f => f.Answer == FactAnswer.Yes).ToList();
                var rejected = current[asset.Id].Where(f => f.Answer == FactAnswer.No).ToList();
                var ignored = current[asset.Id].Where(f => f.Answer == FactAnswer.Ignore).ToList();
                var result = Scoring.Boxes([.. found.Select(f => BoxOf(f.Region))],
                    [.. confirmed.Select(f => BoxOf(f.Region!))], [.. rejected.Select(f => BoxOf(f.Region!))], bar,
                    [.. ignored.Select(f => BoxOf(f.Region!))]);
                total += result.Score;
                if (confirmed.Count + rejected.Count + ignored.Count == 0) continue;
                scored.Add(new ScoredAssetDto(asset, result.Score.Right, result.Score.Wrong, result.Score.Missed, result.Score.NotJudged,
                [
                    .. found.Select((f, i) => new ScoredBoxDto(result.Verdicts[i] switch
                    {
                        Verdict.Right => ScoredAs.Right, Verdict.Wrong => ScoredAs.Wrong, Verdict.Ignored => ScoredAs.Ignored, _ => ScoredAs.NotJudged,
                    }, f.Region, f.Score)),
                    .. result.MissedFacts.Select(i => new ScoredBoxDto(ScoredAs.Missed, confirmed[i].Region!, null)),
                ], result.Score.Ignored));
            }
            static double? Rounded(double? value) => value is { } number ? Math.Round(number, 4) : null;
            return Results.Ok(new RunScoreDto(run.ToDto(), what, bar, scored.Count, total.Right, total.Wrong, total.Missed, total.NotJudged,
                Rounded(total.Precision), Rounded(total.Recall), scored, total.Ignored));
        });

        // Where two runs agree and where they do not, on the files both have finished; and for each box what a
        // person has already said about that place.
        app.MapGet("/runs/{first:long}/compare/{second:long}", async (long first, long second, string? kind, double? minOverlap, NpgsqlDataSource db, FactStore facts, CancellationToken ct) =>
        {
            var bar = minOverlap ?? BoxMatching.DefaultOverlap;
            if (!(bar > 0 && bar <= 1)) return Endpoints.Problem(400, "The overlap that counts as the same must be above 0 and at most 1.");
            if (first == second) return Endpoints.Problem(400, "Pick two different runs.");
            var what = string.IsNullOrWhiteSpace(kind) ? FactKind.Face : kind.Trim();

            await using var conn = await db.OpenConnectionAsync(ct);
            var (runs, paired) = await PairAsync(conn, first, second, what, bar, ct);
            if (runs.Count != 2) return Endpoints.Problem(404, "No such run.");
            var current = await FactsWithBoxesAsync(facts, paired.Select(p => p.Asset.Id), ct);

            var compared = new List<ComparedAssetDto>();
            var overlaps = new List<double>();
            foreach (var p in paired)
            {
                var places = Places(p);
                var said = HeldAgainstFacts(p.Asset, places, current, what);   // the found places come first, in the same order
                string? Answer(int at) => said[at].Judgement?.Answer;
                overlaps.AddRange(p.Match.Pairs.Select(pair => pair.Overlap));
                var (both, onlyFirst) = (p.Match.Pairs.Count, p.Match.OnlyFirst.Count);
                List<ComparedBoxDto> boxes =
                [
                    .. p.Match.Pairs.Select((pair, i) => new ComparedBoxDto(ComparedSide.Both, p.First[pair.First].Region, p.First[pair.First].Score,
                        p.Second[pair.Second].Score, Math.Round(pair.Overlap, 4), p.Second[pair.Second].Region, Answer(i))),
                    .. p.Match.OnlyFirst.Select((at, i) => new ComparedBoxDto(ComparedSide.First, p.First[at].Region, ScoreFirst: p.First[at].Score, Answer: Answer(both + i))),
                    .. p.Match.OnlySecond.Select((at, i) => new ComparedBoxDto(ComparedSide.Second, p.Second[at].Region, ScoreSecond: p.Second[at].Score, Answer: Answer(both + onlyFirst + i))),
                ];
                compared.Add(new ComparedAssetDto(p.Asset, both, onlyFirst, p.Match.OnlySecond.Count, boxes,
                    boxes.Count(box => box.Side != ComparedSide.Both && box.Answer is null)));
            }
            return Results.Ok(new RunComparisonDto(runs[first].ToDto(), runs[second].ToDto(), what, bar, compared.Count,
                compared.Count(c => c.OnlyFirst + c.OnlySecond > 0), compared.Sum(c => c.Both), compared.Sum(c => c.OnlyFirst),
                compared.Sum(c => c.OnlySecond), overlaps.Count == 0 ? null : Math.Round(overlaps.Average(), 4), compared));
        });

        // Two runs gone through together: every place either of them found, with what a person said about it,
        // and the places a person marked that neither found. The Verify place judges the differences from this.
        app.MapGet("/runs/{first:long}/compare/{second:long}/review", async (long first, long second, string? kind, double? minOverlap, NpgsqlDataSource db, FactStore facts, CancellationToken ct) =>
        {
            var bar = minOverlap ?? BoxMatching.DefaultOverlap;
            if (!(bar > 0 && bar <= 1)) return Endpoints.Problem(400, "The overlap that counts as the same must be above 0 and at most 1.");
            if (first == second) return Endpoints.Problem(400, "Pick two different runs.");
            var what = string.IsNullOrWhiteSpace(kind) ? FactKind.Face : kind.Trim();

            await using var conn = await db.OpenConnectionAsync(ct);
            var (runs, paired) = await PairAsync(conn, first, second, what, bar, ct);
            if (runs.Count != 2) return Endpoints.Problem(404, "No such run.");
            var current = await FactsWithBoxesAsync(facts, paired.Select(p => p.Asset.Id), ct);
            var items = paired.SelectMany(p => HeldAgainstFacts(p.Asset, Places(p), current, what)).ToList();
            return Results.Ok(new RunReviewDto(runs[first].ToDto(), what, items, runs[second].ToDto()));
        });

        // ---- the queue, for workers ----

        app.MapPost("/work/lease", async (LeaseRequest request, WorkQueue queue, CancellationToken ct) =>
        {
            var items = await queue.LeaseAsync(request.Runner, Math.Clamp(request.Max, 0, 50), request.Tools, ct);
            return items is null ? Endpoints.Problem(404, "Unknown runner. Say hello first.") : Results.Ok(items);
        });

        app.MapPost("/work/result", async (WorkResult result, WorkQueue queue, CancellationToken ct) =>
        {
            var (outcome, message) = await queue.StoreResultAsync(result, ct);
            return outcome switch
            {
                ResultOutcome.Stored => Results.NoContent(),
                ResultOutcome.NotYours => Endpoints.Problem(409, message!),
                ResultOutcome.RunGone => Endpoints.Problem(410, message!),
                _ => Endpoints.Problem(422, message!),
            };
        });
    }
}
