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

    public static void MapLabels(this WebApplication app)
    {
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
                       (select count(*)::int from run_item i where i.run_id = r.id) as Total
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
