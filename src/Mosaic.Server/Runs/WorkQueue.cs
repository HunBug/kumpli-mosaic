using System.Text.Json;
using Dapper;
using Microsoft.Extensions.Options;
using Mosaic.Contracts;
using Mosaic.Core;
using Npgsql;

namespace Mosaic.Server.Runs;

public enum ResultOutcome { Stored, NotYours, RunGone, Invalid }

/// <summary>
/// Hands out the items of runs to runners and takes their results. The rules that keep it safe:
/// an item is in one runner's hand at a time; an item whose runner vanished comes back after the lease
/// ends; a result is stored only from the runner that holds the item; storing twice gives one set of findings.
/// </summary>
public sealed class WorkQueue(NpgsqlDataSource db, IOptions<MosaicOptions> options)
{
    private static readonly JsonSerializerOptions Json = JsonSerializerOptions.Web;

    private sealed record LeasedRow(long RunId, long AssetId, string Sha256, string MediaType, string Tool, string ToolVersion, string Settings);

    public async Task<long> HelloAsync(RunnerHelloRequest request, CancellationToken ct)
    {
        await using var conn = await db.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        foreach (var tool in request.Tools)
            await conn.ExecuteAsync(new CommandDefinition("""
                insert into tool (name, version, reads, finds, gpu_memory_mb)
                values (@Name, @Version, @reads::jsonb, @finds::jsonb, @GpuMemoryMb)
                on conflict (name, version) do update
                   set reads = excluded.reads, finds = excluded.finds, gpu_memory_mb = excluded.gpu_memory_mb
                """, new
                {
                    tool.Name, tool.Version, tool.GpuMemoryMb,
                    reads = JsonSerializer.Serialize(tool.Reads, Json), finds = JsonSerializer.Serialize(tool.Finds, Json),
                }, tx, cancellationToken: ct));
        var id = await conn.ExecuteScalarAsync<long>(new CommandDefinition("""
            insert into runner (name, tools, info) values (@Name, @tools::jsonb, @info::jsonb)
            on conflict (name) do update set tools = excluded.tools, info = excluded.info, last_seen_at = now()
            returning id
            """, new
            {
                request.Name, tools = JsonSerializer.Serialize(request.Tools, Json),
                info = request.Info?.GetRawText() ?? "{}",
            }, tx, cancellationToken: ct));
        await tx.CommitAsync(ct);
        return id;
    }

    /// <summary>Up to <paramref name="max"/> items for this runner, or null when the runner never said hello.</summary>
    public async Task<IReadOnlyList<WorkItem>?> LeaseAsync(string runnerName, int max, IReadOnlyList<string>? onlyTools, CancellationToken ct)
    {
        var settings = options.Value;
        await using var conn = await db.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        var runner = await conn.QuerySingleOrDefaultAsync<(long Id, bool Paused, string Tools)?>(new CommandDefinition(
            "update runner set last_seen_at = now() where name = @runnerName returning id, paused, tools::text",
            new { runnerName }, tx, cancellationToken: ct));
        if (runner is not { } known) return null;

        // Items whose runner went away come back, or are given up after too many tries.
        await conn.ExecuteAsync(new CommandDefinition("""
            update run_item
               set state = case when attempts >= @MaxAttempts then 'failed' else 'waiting' end,
                   error = 'The runner did not finish this item in time (try ' || attempts || ').',
                   finished_at = case when attempts >= @MaxAttempts then now() end,
                   runner_id = null, leased_until = null
             where state = 'working' and leased_until < now()
            """, new { settings.MaxAttempts }, tx, cancellationToken: ct));

        var tools = JsonSerializer.Deserialize<List<ToolInfo>>(known.Tools, Json) ?? [];
        if (onlyTools is not null) tools = [.. tools.Where(t => onlyTools.Contains(t.Name))];
        if (known.Paused || tools.Count == 0 || max <= 0)
        {
            await tx.CommitAsync(ct);
            return [];
        }

        var rows = await conn.QueryAsync<LeasedRow>(new CommandDefinition("""
            with picked as (
                select i.run_id, i.asset_id
                  from run_item i join run r on r.id = i.run_id
                 where i.state = 'waiting' and not r.stopped
                   and exists (select 1 from unnest(@names, @versions) as t(name, version)
                                where t.name = r.tool and t.version = r.tool_version)
                 order by i.run_id, i.asset_id
                 limit @max
                   for update of i skip locked),
            leased as (
                update run_item i
                   set state = 'working', runner_id = @runnerId, attempts = i.attempts + 1, started_at = now(),
                       leased_until = now() + make_interval(secs => @LeaseSeconds), error = null
                  from picked where i.run_id = picked.run_id and i.asset_id = picked.asset_id
                returning i.run_id, i.asset_id)
            select l.run_id as RunId, l.asset_id as AssetId, a.sha256 as Sha256, a.media_type as MediaType,
                   r.tool as Tool, r.tool_version as ToolVersion, r.settings::text as Settings
              from leased l join run r on r.id = l.run_id join asset a on a.id = l.asset_id
             order by l.run_id, l.asset_id
            """, new
            {
                runnerId = known.Id, max, settings.LeaseSeconds,
                names = tools.Select(t => t.Name).ToArray(), versions = tools.Select(t => t.Version).ToArray(),
            }, tx, cancellationToken: ct));
        await tx.CommitAsync(ct);

        return [.. rows.Select(r => new WorkItem(r.RunId, r.AssetId, r.Sha256, r.MediaType, r.Tool, r.ToolVersion,
            JsonDocument.Parse(r.Settings).RootElement))];
    }

    public async Task<(ResultOutcome Outcome, string? Message)> StoreResultAsync(WorkResult result, CancellationToken ct)
    {
        var problem = result.Ok ? Validate(result.Findings ?? []) : null;

        await using var conn = await db.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        var item = await conn.QuerySingleOrDefaultAsync<(string State, string? Runner, int Attempts)?>(new CommandDefinition("""
            select i.state, r.name, i.attempts
              from run_item i left join runner r on r.id = i.runner_id
             where i.run_id = @RunId and i.asset_id = @AssetId
               for update of i
            """, new { result.RunId, result.AssetId }, tx, cancellationToken: ct));
        if (item is not { } held) return (ResultOutcome.RunGone, "This run or item no longer exists.");
        if (held.State != ItemState.Working || held.Runner != result.Runner)
            return (ResultOutcome.NotYours, "This item is not in this runner's hand (any more).");

        if (result.Ok && problem is null)
        {
            // Safe to repeat: whatever an earlier try stored for this item is replaced.
            await conn.ExecuteAsync(new CommandDefinition(
                "delete from finding where run_id = @RunId and asset_id = @AssetId",
                new { result.RunId, result.AssetId }, tx, cancellationToken: ct));
            foreach (var finding in result.Findings ?? [])
            {
                var findingId = await conn.ExecuteScalarAsync<long>(new CommandDefinition("""
                    insert into finding (run_id, asset_id, kind, region, score, data)
                    values (@RunId, @AssetId, @Kind, @region::jsonb, @Score, @data::jsonb)
                    returning id
                    """, new
                    {
                        result.RunId, result.AssetId, finding.Kind, finding.Score,
                        region = finding.Region is { } r && (r.Box is not null || r.Time is not null) ? JsonSerializer.Serialize(r, Json) : null,
                        data = finding.Data is { ValueKind: JsonValueKind.Object } d ? d.GetRawText() : "{}",
                    }, tx, cancellationToken: ct));
                if (finding.Embedding is { } embedding)
                    await conn.ExecuteAsync(new CommandDefinition("""
                        insert into finding_embedding (finding_id, model, dims, embedding)
                        values (@findingId, @Model, @dims, @vector::vector)
                        """, new
                        {
                            findingId, embedding.Model, dims = embedding.Vector.Count,
                            vector = "[" + string.Join(',', embedding.Vector.Select(v => v.ToString("R", System.Globalization.CultureInfo.InvariantCulture))) + "]",
                        }, tx, cancellationToken: ct));
            }
            await conn.ExecuteAsync(new CommandDefinition("""
                update run_item set state = 'done', finished_at = now(), duration_ms = @DurationMs, error = null, leased_until = null
                 where run_id = @RunId and asset_id = @AssetId
                """, new { result.RunId, result.AssetId, result.DurationMs }, tx, cancellationToken: ct));
        }
        else
        {
            var error = problem ?? (string.IsNullOrWhiteSpace(result.Error) ? "The tool failed without saying why." : result.Error.Trim());
            // What a tool returns wrongly once it returns wrongly again: no second try for that.
            var giveUp = problem is not null || held.Attempts >= options.Value.MaxAttempts;
            await conn.ExecuteAsync(new CommandDefinition("""
                update run_item
                   set state = @state, error = @error, duration_ms = @DurationMs, leased_until = null,
                       runner_id = case when @state = 'failed' then runner_id end,
                       finished_at = case when @state = 'failed' then now() end
                 where run_id = @RunId and asset_id = @AssetId
                """, new
                {
                    result.RunId, result.AssetId, result.DurationMs, error = Shorten(error),
                    state = giveUp ? ItemState.Failed : ItemState.Waiting,
                }, tx, cancellationToken: ct));
        }
        await tx.CommitAsync(ct);
        return problem is null ? (ResultOutcome.Stored, null) : (ResultOutcome.Invalid, problem);
    }

    private static string? Validate(IReadOnlyList<FindingDto> findings)
    {
        foreach (var finding in findings)
        {
            if (string.IsNullOrWhiteSpace(finding.Kind)) return "The tool returned a finding without a kind.";
            if (finding.Score is { } score && !double.IsFinite(score)) return "The tool returned a score that is not a number.";
            if (finding.Region?.Box is { } box)
            {
                var problem = Box.FromArray(box) is { } parsed ? parsed.Problem() : "A box needs four numbers.";
                if (problem is not null) return "The tool returned a bad region. " + problem;
            }
            if (finding.Embedding is { } embedding)
            {
                if (string.IsNullOrWhiteSpace(embedding.Model)) return "The tool returned an embedding without the name of its model.";
                if (embedding.Vector.Count is 0 or > 8192 || embedding.Vector.Any(v => !float.IsFinite(v)))
                    return "The tool returned an embedding that is empty, too long or not made of numbers.";
            }
            if (finding.Region?.Time is { } time && (time.Count != 2 || !(time[0] >= 0) || !(time[1] >= time[0])))
                return "The tool returned a bad region. A time range needs a start and an end in seconds, start first.";
        }
        return null;
    }

    private static string Shorten(string text) => text.Length <= 2000 ? text : text[..2000] + "…";
}
