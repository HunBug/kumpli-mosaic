using System.Text.Json;
using Dapper;
using Mosaic.Contracts;
using Mosaic.Core;
using Mosaic.Server.Facts;
using Npgsql;

namespace Mosaic.Server.Api;

/// <summary>Labels for whole photos (levels) and for boxes in them (what of a body is seen), to be judged by a person.</summary>
public static class LabelEndpoints
{
    private static readonly JsonSerializerOptions Json = JsonSerializerOptions.Web;

    /// <summary>
    /// The embedding models that gave the photos of a sample a whole-photo embedding, the smallest vectors first.
    /// Our own level model is trained once on each, so a larger embedding model can be held against a smaller one.
    /// </summary>
    private static async Task<List<string>> PhotoModelsAsync(NpgsqlConnection conn, long sample, CancellationToken ct) =>
        [.. await conn.QueryAsync<string>(new CommandDefinition("""
            select e.model from sample_asset sa
              join finding f on f.asset_id = sa.asset_id and f.kind = 'photo' and f.region is null
              join finding_embedding e on e.finding_id = f.id
             where sa.sample_id = @sample group by e.model order by max(e.dims), e.model
            """, new { sample }, cancellationToken: ct))];

    /// <summary>The name our own level model runs under, for one embedding model.</summary>
    private static string OwnTool(string model) => $"{BuiltInTool.OwnLevels}:{model}";

    private static float[] Parse(string vector) =>
        [.. vector.Trim('[', ']').Split(',').Select(v => float.Parse(v, System.Globalization.CultureInfo.InvariantCulture))];

    /// <summary>The whole-photo embedding of each photo of a sample that has one (the newest, when several runs made one).</summary>
    private static async Task<Dictionary<long, float[]>> SampleVectorsAsync(NpgsqlConnection conn, long sample, string model, CancellationToken ct)
    {
        var rows = (await conn.QueryAsync<(long AssetId, string Vector)>(new CommandDefinition("""
            select distinct on (sa.asset_id) sa.asset_id, e.embedding::text
              from sample_asset sa
              join finding f on f.asset_id = sa.asset_id and f.kind = 'photo' and f.region is null
              join finding_embedding e on e.finding_id = f.id and e.model = @model
             where sa.sample_id = @sample order by sa.asset_id, f.id desc
            """, new { sample, model }, cancellationToken: ct))).ToList();
        return rows.AsParallel().Select(row => (row.AssetId, Vector: Parse(row.Vector))).ToDictionary(row => row.AssetId, row => row.Vector);
    }

    private static string Two(double? value) => value is { } number ? number.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) : "–";

    public static void MapLabels(this WebApplication app)
    {
        // Trains our own level model on every photo that has a level from a person and an embedding (of any
        // sample), and lets it say its level of each photo of this sample, as a run like any tool's. Of a photo
        // it learnt from it says what a model trained without that photo says, so its score is an honest one.
        app.MapPost("/samples/{id:long}/labels/train", async (long id, NpgsqlDataSource db, CancellationToken ct) =>
        {
            await using var conn = await db.OpenConnectionAsync(ct);
            if (!await conn.ExecuteScalarAsync<bool>(new CommandDefinition("select exists (select 1 from sample where id = @id)", new { id }, cancellationToken: ct)))
                return Endpoints.Problem(404, "No such sample.");
            var models = await PhotoModelsAsync(conn, id, ct);
            if (models.Count == 0)
                return Endpoints.Problem(400, "No photo of this sample has a whole-photo embedding yet. Run siglip-so400m (or siglip) on the sample first.");
            // Once on each embedding model, the smallest first: the answer given back is the largest one's.
            LabelTrainDto? trained = null;
            string? problem = null;
            foreach (var model in models)
            {
                var learn = (await conn.QueryAsync<(long AssetId, string Level, string Vector)>(new CommandDefinition("""
                    select distinct on (k.asset_id) k.asset_id, k.value, e.embedding::text
                      from fact_current k
                      join finding f on f.asset_id = k.asset_id and f.kind = 'photo' and f.region is null
                      join finding_embedding e on e.finding_id = f.id and e.model = @model
                     where k.kind = 'level' order by k.asset_id, k.id desc, f.id desc
                    """, new { model }, cancellationToken: ct)))
                    .Where(row => Levels.Rank(row.Level) is not null).ToList();
                var ranks = learn.Select(row => Levels.Rank(row.Level)!.Value).ToList();
                var vectors = learn.AsParallel().AsOrdered().Select(row => Parse(row.Vector)).ToList();
                var sides = Enumerable.Range(1, Levels.All.Count - 1).Select(cut => (Are: ranks.Count(r => r >= cut), AreNot: ranks.Count(r => r < cut))).ToList();
                if (!sides.Any(side => side.Are >= LevelModel.MinEach && side.AreNot >= LevelModel.MinEach))
                {
                    problem = $"Too few levels to learn from: the model needs at least {LevelModel.MinEach} photos that are mild or more and {LevelModel.MinEach} that are none "
                        + $"(now {sides[0].Are} and {sides[0].AreNot}), each with an embedding from a siglip tool.";
                    continue;
                }

                // How well it sorts, on photos it had not seen; and the same with half of the levels, to see whether more would help.
                double? Sorted(IReadOnlyList<double[]> answers, IReadOnlyList<int> truth, int cut) =>
                    LevelScoring.Score([.. answers.Select((sure, i) => new LevelCase(Levels.All[truth[i]], LevelModel.LevelOf(sure), sure[cut]))])[cut].AveragePrecision;
                var honest = LevelModel.HonestAnswers(vectors, ranks);
                var half = Enumerable.Range(0, ranks.Count).OrderBy(i => ranks[i]).Where((_, n) => n % 2 == 0).ToList();
                var halfRanks = half.Select(i => ranks[i]).ToList();
                var honestHalf = LevelModel.HonestAnswers([.. half.Select(i => vectors[i])], halfRanks);
                var learner = LevelModel.Train(vectors, ranks);
                var cuts = sides.Select((side, cut) => new LabelCutDto(Levels.All[cut + 1], side.Are, side.AreNot, learner.Learnt[cut],
                    learner.Learnt[cut] ? Sorted(honest, ranks, cut) : null,
                    learner.Learnt[cut] && halfRanks.Count(r => r > cut) >= LevelModel.MinEach ? Sorted(honestHalf, halfRanks, cut) : null)).ToList();

                // In words, for the question that matters most and could be learnt: "nude or more" before "mild or more".
                var main = cuts.Where(cut => cut.Learnt).OrderBy(cut => cut.Cut == Levels.Nude ? 0 : cut.Cut == Levels.Mild ? 1 : 2).First();
                var verdict = main.SortedWithHalf is not { } before || main.Sorted is not { } now ? "too few levels yet to say whether more would help"
                    : now - before > 0.03 ? "more levels still help"
                    : now >= 0.9 ? "it sorts well, and more levels of the same kind add little"
                    : "more levels of the same kind add little: its mistakes need other photos (see \"Most useful first\"), or a better model";
                var note = $"On {model}: learnt from {learn.Count} photos with a level. On photos it had not seen, {main.Cut} or more: AP {Two(main.Sorted)}"
                    + (main.SortedWithHalf is null ? "" : $" (with half of the levels {Two(main.SortedWithHalf)})") + $": {verdict}."
                    + (cuts.Any(cut => !cut.Learnt) ? "  Not learnt (too few photos): " + string.Join(", ", cuts.Where(cut => !cut.Learnt).Select(cut => cut.Cut + " or more")) + "." : "");

                var ofSample = await SampleVectorsAsync(conn, id, model, ct);
                var seen = learn.Select((row, i) => (row.AssetId, i)).ToDictionary(pair => pair.AssetId, pair => pair.i);
                var says = ofSample.Select(photo => (photo.Key, Sure: seen.TryGetValue(photo.Key, out var i) ? honest[i] : learner.Sure(photo.Value))).ToList();

                await using var tx = await conn.BeginTransactionAsync(ct);
                // The model before this one has nothing more to say.
                await conn.ExecuteAsync(new CommandDefinition("delete from run where tool = @tool and sample_id = @id and kind <> 'promoted'",
                    new { id, tool = OwnTool(model) }, tx, cancellationToken: ct));
                var runId = await conn.ExecuteScalarAsync<long>(new CommandDefinition("""
                    insert into run (tool, tool_version, settings, sample_id, note)
                    values (@tool, 'logreg-siglip2-1', @settings::jsonb, @id, @note) returning id
                    """, new { id, tool = OwnTool(model), note, settings = JsonSerializer.Serialize(new { model, photos = learn.Count, cuts }, Json) }, tx, cancellationToken: ct));
                await conn.ExecuteAsync(new CommandDefinition("""
                    insert into run_item (run_id, asset_id, state, finished_at)
                    select @runId, asset_id, 'done', now() from unnest(@assets) as t(asset_id)
                    """, new { runId, assets = says.Select(s => s.Key).ToArray() }, tx, cancellationToken: ct));
                await conn.ExecuteAsync(new CommandDefinition("""
                    insert into finding (run_id, asset_id, kind, score, data)
                    select @runId, asset_id, 'nsfw', score, data::jsonb from unnest(@assets, @scores, @data) as t(asset_id, score, data)
                    """, new
                    {
                        runId,
                        assets = says.Select(s => s.Key).ToArray(),
                        scores = says.Select(s => (float)Math.Round(s.Sure[0], 4)).ToArray(),
                        data = says.Select(s => JsonSerializer.Serialize(new
                        {
                            label = "level: " + LevelModel.LevelOf(s.Sure), level = LevelModel.LevelOf(s.Sure),
                            sure = s.Sure.Select(p => Math.Round(p, 4)), unseen = seen.ContainsKey(s.Key),
                        })).ToArray(),
                    }, tx, cancellationToken: ct));
                await tx.CommitAsync(ct);
                trained = new LabelTrainDto(runId, learn.Count, cuts, note);
            }
            return trained is null ? Endpoints.Problem(400, problem ?? "Nothing to learn from.") : Results.Ok(trained);
        });

        // The photos of the sample without a level, the most useful to give one first: those the tools are least
        // sure of or think likely (our own model when there is one, else how far the ready tools are apart), but
        // not photos that look like one that has its level or comes earlier in this list.
        app.MapGet("/samples/{id:long}/labels/useful", async (long id, NpgsqlDataSource db, CancellationToken ct) =>
        {
            await using var conn = await db.OpenConnectionAsync(ct);
            var assets = (await conn.QueryAsync<(long Id, bool Judged)>(new CommandDefinition("""
                select sa.asset_id, exists (select 1 from fact_current k where k.asset_id = sa.asset_id and k.kind = 'level')
                  from sample_asset sa where sa.sample_id = @id order by sa.position
                """, new { id }, cancellationToken: ct))).ToList();
            var said = (await conn.QueryAsync<(long AssetId, string Tool, double? Score, string? Sure)>(new CommandDefinition("""
                select f.asset_id, r.tool, f.score::float8, (f.data->'sure')::text from finding f join run r on r.id = f.run_id
                 where f.kind = 'nsfw' and f.region is null
                   and r.id in (select max(x.id) from run x
                                 where x.sample_id = @id and exists (select 1 from finding b where b.run_id = x.id and b.kind = 'nsfw')
                                 group by x.tool)
                """, new { id }, cancellationToken: ct))).ToLookup(s => s.AssetId);
            // Our own model on the largest embedding model counts, and that model's vectors say what looks alike.
            var models = await PhotoModelsAsync(conn, id, ct);
            var vectors = models.Count == 0 ? [] : await SampleVectorsAsync(conn, id, models[^1], ct);
            var best = models.Select(OwnTool).LastOrDefault(tool => said.Any(of => of.Any(s => s.Tool == tool)));
            var worth = assets.Select(asset =>
            {
                var own = said[asset.Id].FirstOrDefault(s => s.Tool == best && s.Sure is not null);
                double unsure, likely;
                if (own.Sure is { } text)
                {
                    var sure = JsonSerializer.Deserialize<double[]>(text)!;
                    (unsure, likely) = (sure.Max(p => 1 - Math.Abs(2 * p - 1)), sure[0]);
                }
                else
                {
                    var scores = said[asset.Id].Select(s => s.Score ?? 0).ToList();
                    (unsure, likely) = scores.Count == 0 ? (0, 0) : (scores.Count > 1 ? scores.Max() - scores.Min() : 0, scores.Average());
                }
                return Math.Max(0.02, 0.6 * unsure + 0.4 * likely);
            }).ToList();
            var order = UsefulFirst.Order([.. assets.Select(asset => vectors.GetValueOrDefault(asset.Id))], worth, [.. assets.Select(asset => asset.Judged)]);
            return Results.Ok(order.Select(i => assets[i].Id));
        });

        // Every photo of a sample with the level a person gave it and what each tool said of it as a whole.
        // Of each tool the newest run on this sample counts. Not in pages yet: one line per photo is small.
        app.MapGet("/samples/{id:long}/labels", async (long id, NpgsqlDataSource db, FactStore facts, CancellationToken ct) =>
        {
            await using var conn = await db.OpenConnectionAsync(ct);
            var sample = await conn.QuerySingleOrDefaultAsync<SampleDto>(new CommandDefinition(
                $"select {Endpoints.SampleColumns} from sample s where s.id = @id", new { id }, cancellationToken: ct));
            if (sample is null) return Endpoints.Problem(404, "No such sample.");

            var runs = (await conn.QueryAsync<LabelRunDto>(new CommandDefinition("""
                select r.id as RunId, r.tool as Tool, r.tool_version as ToolVersion,
                       exists (select 1 from finding f where f.run_id = r.id and f.kind = 'body') as Boxes,
                       (select count(*)::int from run_item i where i.run_id = r.id and i.state = 'done') as Done,
                       (select count(*)::int from run_item i where i.run_id = r.id) as Total,
                       r.note as Note
                  from run r
                 where r.id in (select max(x.id) from run x
                                 where x.sample_id = @id and exists (select 1 from finding f where f.run_id = x.id and f.kind = 'nsfw')
                                 group by x.tool)
                 order by r.tool
                """, new { id }, cancellationToken: ct))).ToList();
            var said = (await conn.QueryAsync<(long AssetId, long RunId, string? Level, double? Score)>(new CommandDefinition("""
                select f.asset_id, f.run_id, f.data->>'level', f.score::float8 from finding f
                 where f.run_id = any(@runs) and f.kind = 'nsfw' and f.region is null order by f.run_id, f.id
                """, new { runs = runs.Select(r => r.RunId).ToArray() }, cancellationToken: ct)))
                .Where(s => s.Level is not null).ToLookup(s => s.AssetId);
            var assets = (await conn.QueryAsync<AssetDto>(new CommandDefinition($"""
                select {Endpoints.AssetColumns}
                  from sample_asset sa join asset a on a.id = sa.asset_id {Endpoints.BestDateJoin}
                 where sa.sample_id = @id order by sa.position
                """, new { id }, cancellationToken: ct))).ToList();
            var levels = (await facts.CurrentForAssetsAsync([.. assets.Select(a => a.Id)], ct))
                .Where(f => f.Kind == FactKind.Level).GroupBy(f => f.AssetId).ToDictionary(g => g.Key, g => g.Last());

            return Results.Ok(new LabelSheetDto(sample, runs, [.. assets.Select(asset => new LabelItemDto(asset, levels.GetValueOrDefault(asset.Id),
                [.. said[asset.Id].Select(s => new SaidDto(s.RunId, s.Level!, Math.Round(s.Score ?? 0, 4)))]))]));
        });

        // One photo: the labelled boxes of the newest run of each tool on this sample, and what a person said of boxes in it.
        app.MapGet("/samples/{id:long}/labels/{asset:long}", async (long id, long asset, NpgsqlDataSource db, FactStore facts, CancellationToken ct) =>
        {
            await using var conn = await db.OpenConnectionAsync(ct);
            var boxes = (await conn.QueryAsync<(long Id, long RunId, string Region, double? Score, string? Label)>(new CommandDefinition("""
                select f.id, f.run_id, f.region::text, f.score::float8, f.data->>'label' from finding f
                 where f.asset_id = @asset and f.kind = 'body' and f.region ? 'box'
                   and f.run_id in (select max(x.id) from run x
                                     where x.sample_id = @id and exists (select 1 from finding b where b.run_id = x.id and b.kind = 'body')
                                     group by x.tool)
                 order by f.run_id, f.id
                """, new { id, asset }, cancellationToken: ct)))
                .Select(f => new LabelBoxDto(f.Id, f.RunId, JsonSerializer.Deserialize<RegionDto>(f.Region, Json)!, f.Score, f.Label ?? "body"))
                .Where(box => Box.FromArray(box.Region.Box) is not null).ToList();
            var said = (await facts.CurrentForAssetsAsync([asset], ct)).Where(f => f.Kind == FactKind.Body && Box.FromArray(f.Region?.Box) is not null).ToList();
            return Results.Ok(new LabelBoxesDto(boxes, said));
        });

        // The labelled boxes of each tool's newest run on the sample, held against what a person said of boxes:
        // a box is right when a confirmed box of the same label is on its place. Only photos the run has done count.
        app.MapGet("/samples/{id:long}/labels/box-score", async (long id, NpgsqlDataSource db, FactStore facts, CancellationToken ct) =>
        {
            await using var conn = await db.OpenConnectionAsync(ct);
            var runs = (await conn.QueryAsync<(long Id, string Tool)>(new CommandDefinition("""
                select r.id, r.tool from run r
                 where r.id in (select max(x.id) from run x
                                 where x.sample_id = @id and exists (select 1 from finding b where b.run_id = x.id and b.kind = 'body')
                                 group by x.tool)
                 order by r.tool
                """, new { id }, cancellationToken: ct))).ToList();
            var assets = (await conn.QueryAsync<long>(new CommandDefinition(
                "select asset_id from sample_asset where sample_id = @id", new { id }, cancellationToken: ct))).ToList();
            var said = (await facts.CurrentForAssetsAsync(assets, ct))
                .Where(f => f.Kind == FactKind.Body && f.Value is not null && Box.FromArray(f.Region?.Box) is not null).ToLookup(f => f.AssetId);
            static double? Rounded(double? value) => value is { } number ? Math.Round(number, 4) : null;

            var scores = new List<LabelBoxScoreDto>();
            foreach (var run in runs)
            {
                var found = (await conn.QueryAsync<(long AssetId, string Region, string? Label)>(new CommandDefinition("""
                    select f.asset_id, f.region::text, f.data->>'label' from finding f
                     where f.run_id = @run and f.kind = 'body' and f.region ? 'box' order by f.id
                    """, new { run = run.Id }, cancellationToken: ct)))
                    .Select(f => (f.AssetId, Label: f.Label ?? "body", Box: Box.FromArray(JsonSerializer.Deserialize<RegionDto>(f.Region, Json)!.Box)))
                    .Where(f => f.Box is not null).ToLookup(f => f.AssetId);
                var done = await conn.QueryAsync<long>(new CommandDefinition(
                    "select asset_id from run_item where run_id = @run and state = 'done'", new { run = run.Id }, cancellationToken: ct));
                var byLabel = new SortedDictionary<string, BoxScore>(StringComparer.Ordinal);
                foreach (var asset in done)
                {
                    var labels = found[asset].Select(f => f.Label).Concat(said[asset].Select(f => f.Value!)).Distinct();
                    foreach (var label in labels)
                    {
                        List<Box> Of(string answer) => [.. said[asset].Where(f => f.Value == label && f.Answer == answer).Select(f => Box.FromArray(f.Region!.Box)!.Value)];
                        var result = Scoring.Boxes([.. found[asset].Where(f => f.Label == label).Select(f => f.Box!.Value)],
                            Of(FactAnswer.Yes), Of(FactAnswer.No), Scoring.DefaultOverlap, Of(FactAnswer.Ignore));
                        byLabel[label] = byLabel.GetValueOrDefault(label, BoxScore.Zero) + result.Score;
                    }
                }
                var total = byLabel.Values.Aggregate(BoxScore.Zero, (sum, one) => sum + one);
                scores.Add(new LabelBoxScoreDto(run.Id, run.Tool, total.Right, total.Wrong, total.Missed, total.NotJudged, total.Ignored,
                    Rounded(total.Precision), Rounded(total.Recall),
                    [.. byLabel.Where(pair => pair.Value.Right + pair.Value.Wrong + pair.Value.Missed > 0)
                        .Select(pair => new LabelCountDto(pair.Key, pair.Value.Right, pair.Value.Wrong, pair.Value.Missed))]));
            }
            return Results.Ok(scores);
        });
    }
}
