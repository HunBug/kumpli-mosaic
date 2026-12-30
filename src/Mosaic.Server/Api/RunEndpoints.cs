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
            var deleted = await conn.ExecuteAsync(new CommandDefinition("delete from run where id = @id", new { id }, cancellationToken: ct));
            return deleted == 0 ? Endpoints.Problem(404, "No such run.") : Results.NoContent();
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
        app.MapGet("/runs/{id:long}/review", async (long id, string? kind, NpgsqlDataSource db, FactStore facts, CancellationToken ct) =>
        {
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
            var current = (await facts.CurrentForAssetsAsync(assets.Keys, ct))
                .Where(f => Box.FromArray(f.Region?.Box) is not null).ToLookup(f => (f.AssetId, f.Kind));

            static Box BoxOf(RegionDto region) => Box.FromArray(region.Box)!.Value;
            var items = new List<ReviewItemDto>();
            foreach (var asset in assets.Values)
            {
                var found = findings[asset.Id].ToList();
                var judged = current[(asset.Id, what)].ToList();
                var match = BoxMatching.Match([.. found.Select(f => BoxOf(f.Region))], [.. judged.Select(f => BoxOf(f.Region!))]);
                var judgement = match.Pairs.ToDictionary(pair => pair.First, pair => judged[pair.Second]);
                // A place a person confirmed that the run has nothing on: the run missed it.
                var missed = match.OnlySecond.Select(i => judged[i]).Where(f => f.Answer == FactAnswer.Yes).ToList();

                var places = found.Select((f, i) => (FindingId: (long?)f.Id, f.Region, f.Score, Judgement: judgement.GetValueOrDefault(i)))
                    .Concat(missed.Select(f => (FindingId: (long?)null, Region: f.Region!, Score: (double?)null, Judgement: (FactDto?)f))).ToList();
                var named = what == FactKind.Face ? current[(asset.Id, FactKind.Person)].Where(f => f.Answer == FactAnswer.Yes).ToList() : [];
                var who = BoxMatching.Match([.. places.Select(p => BoxOf(p.Region))], [.. named.Select(f => BoxOf(f.Region!))])
                    .Pairs.ToDictionary(pair => pair.First, pair => named[pair.Second]);
                items.AddRange(places.Select((p, i) => new ReviewItemDto(p.FindingId, asset, p.Region, p.Score, p.Judgement, who.GetValueOrDefault(i))));
            }
            return Results.Ok(new RunReviewDto(run.ToDto(), what, items));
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

            static Box BoxOf(RegionDto region) => Box.FromArray(region.Box)!.Value;
            var total = BoxScore.Zero;
            var scored = new List<ScoredAssetDto>();
            foreach (var asset in assets)
            {
                var found = findings[asset.Id].ToList();
                var confirmed = current[asset.Id].Where(f => f.Answer == FactAnswer.Yes).ToList();
                var rejected = current[asset.Id].Where(f => f.Answer == FactAnswer.No).ToList();
                var result = Scoring.Boxes([.. found.Select(f => BoxOf(f.Region))],
                    [.. confirmed.Select(f => BoxOf(f.Region!))], [.. rejected.Select(f => BoxOf(f.Region!))], bar);
                total += result.Score;
                if (confirmed.Count + rejected.Count == 0) continue;
                scored.Add(new ScoredAssetDto(asset, result.Score.Right, result.Score.Wrong, result.Score.Missed, result.Score.NotJudged,
                [
                    .. found.Select((f, i) => new ScoredBoxDto(result.Verdicts[i] switch
                    {
                        Verdict.Right => ScoredAs.Right, Verdict.Wrong => ScoredAs.Wrong, _ => ScoredAs.NotJudged,
                    }, f.Region, f.Score)),
                    .. result.MissedFacts.Select(i => new ScoredBoxDto(ScoredAs.Missed, confirmed[i].Region!, null)),
                ]));
            }
            static double? Rounded(double? value) => value is { } number ? Math.Round(number, 4) : null;
            return Results.Ok(new RunScoreDto(run.ToDto(), what, bar, scored.Count, total.Right, total.Wrong, total.Missed, total.NotJudged,
                Rounded(total.Precision), Rounded(total.Recall), scored));
        });

        // Where two runs agree and where they do not, on the files both have finished.
        app.MapGet("/runs/{first:long}/compare/{second:long}", async (long first, long second, string? kind, double? minOverlap, NpgsqlDataSource db, CancellationToken ct) =>
        {
            var bar = minOverlap ?? BoxMatching.DefaultOverlap;
            if (!(bar > 0 && bar <= 1)) return Endpoints.Problem(400, "The overlap that counts as the same must be above 0 and at most 1.");
            if (first == second) return Endpoints.Problem(400, "Pick two different runs.");
            var what = string.IsNullOrWhiteSpace(kind) ? "face" : kind.Trim();

            await using var conn = await db.OpenConnectionAsync(ct);
            var runs = (await conn.QueryAsync<RunRow>(new CommandDefinition(
                RunSelect + " where r.id in (@first, @second)", new { first, second }, cancellationToken: ct))).ToDictionary(r => r.Id);
            if (runs.Count != 2) return Endpoints.Problem(404, "No such run.");

            var assets = await conn.QueryAsync<AssetDto>(new CommandDefinition($"""
                select {Endpoints.AssetColumns}
                  from run_item x join run_item y on y.asset_id = x.asset_id
                  join asset a on a.id = x.asset_id {Endpoints.BestDateJoin}
                 where x.run_id = @first and y.run_id = @second and x.state = 'done' and y.state = 'done'
                 order by a.id
                """, new { first, second }, cancellationToken: ct));
            var findings = (await conn.QueryAsync<(long RunId, long AssetId, string Region, double? Score)>(new CommandDefinition("""
                select run_id, asset_id, region::text, score::float8 from finding
                 where run_id in (@first, @second) and kind = @what and region ? 'box'
                 order by id
                """, new { first, second, what }, cancellationToken: ct)))
                .Select(f => (f.RunId, f.AssetId, f.Score, Region: JsonSerializer.Deserialize<RegionDto>(f.Region, Json)!))
                .Where(f => Box.FromArray(f.Region.Box) is not null)
                .ToLookup(f => (f.RunId, f.AssetId));

            var compared = new List<ComparedAssetDto>();
            var overlaps = new List<double>();
            foreach (var asset in assets)
            {
                var a = findings[(first, asset.Id)].ToList();
                var b = findings[(second, asset.Id)].ToList();
                var match = BoxMatching.Match(
                    [.. a.Select(f => Box.FromArray(f.Region.Box)!.Value)], [.. b.Select(f => Box.FromArray(f.Region.Box)!.Value)], bar);
                overlaps.AddRange(match.Pairs.Select(pair => pair.Overlap));
                compared.Add(new ComparedAssetDto(asset, match.Pairs.Count, match.OnlyFirst.Count, match.OnlySecond.Count,
                [
                    .. match.Pairs.Select(pair => new ComparedBoxDto(ComparedSide.Both, a[pair.First].Region, a[pair.First].Score,
                        b[pair.Second].Score, Math.Round(pair.Overlap, 4), b[pair.Second].Region)),
                    .. match.OnlyFirst.Select(i => new ComparedBoxDto(ComparedSide.First, a[i].Region, ScoreFirst: a[i].Score)),
                    .. match.OnlySecond.Select(i => new ComparedBoxDto(ComparedSide.Second, b[i].Region, ScoreSecond: b[i].Score)),
                ]));
            }
            return Results.Ok(new RunComparisonDto(runs[first].ToDto(), runs[second].ToDto(), what, bar, compared.Count,
                compared.Count(c => c.OnlyFirst + c.OnlySecond > 0), compared.Sum(c => c.Both), compared.Sum(c => c.OnlyFirst),
                compared.Sum(c => c.OnlySecond), overlaps.Count == 0 ? null : Math.Round(overlaps.Average(), 4), compared));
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
