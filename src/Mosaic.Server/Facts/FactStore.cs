using System.Text;
using System.Text.Json;
using Dapper;
using Microsoft.Extensions.Options;
using Mosaic.Contracts;
using Mosaic.Core;
using Npgsql;

namespace Mosaic.Server.Facts;

public sealed class FactRefusedException(int status, string message) : Exception(message)
{
    public int Status { get; } = status;
}

/// <summary>
/// The only code that writes facts. It can add a fact and nothing else: there is no update and no delete
/// here, and the database refuses both as well. Every fact is also written to plain files, one JSON line
/// each, keyed by content hash, so the verified set can be read without Mosaic and survives the database.
/// </summary>
public sealed class FactStore(NpgsqlDataSource db, IOptions<MosaicOptions> options, ILogger<FactStore> logger)
{
    private static readonly JsonSerializerOptions Json = JsonSerializerOptions.Web;
    private readonly string _folder = Path.GetFullPath(options.Value.FactsDir);
    private readonly SemaphoreSlim _fileLock = new(1, 1);

    /// <summary>One line of a facts file. Nothing in it depends on this database: assets by hash, the rest by uid.</summary>
    private sealed record Line(
        Guid Uid, string Sha256, RegionDto? Region, string Kind, string Answer, LinePerson? Person, Guid? Replaces,
        JsonElement Source, string By, DateTime At, string? Value = null);

    private sealed record LinePerson(Guid Uid, string Name, string Kind);

    private sealed record FactRow(
        long Id, Guid Uid, long AssetId, string? Region, string Kind, string Answer, long? PersonId, Guid? PersonUid,
        string? PersonName, string? PersonKind, long? Replaces, string Source, string CreatedBy, DateTime CreatedAt, bool IsCurrent, string? Value)
    {
        public FactDto ToDto() => new(Id, Uid, AssetId, Region is null ? null : JsonSerializer.Deserialize<RegionDto>(Region, Json),
            Kind, Answer, PersonId is null ? null : new PersonDto(PersonId.Value, PersonUid!.Value, PersonName!, PersonKind!),
            Replaces, JsonDocument.Parse(Source).RootElement, CreatedBy, CreatedAt, IsCurrent, Value);
    }

    private const string FactSelect = """
        select f.id as Id, f.uid as Uid, f.asset_id as AssetId, f.region::text as Region, f.kind as Kind, f.answer as Answer,
               f.person_id as PersonId, p.uid as PersonUid, p.name as PersonName, p.kind as PersonKind,
               f.replaces as Replaces, f.source::text as Source, f.created_by as CreatedBy, f.created_at as CreatedAt,
               (f.answer <> 'withdrawn' and not exists (select 1 from fact n where n.replaces = f.id)) as IsCurrent,
               f.value as Value
          from fact f left join person p on p.id = f.person_id
        """;

    public async Task<FactDto> AddAsync(CreateFactRequest request, CancellationToken ct)
    {
        if (!FactKind.All.Contains(request.Kind)) throw new FactRefusedException(400, "Unknown kind of fact.");
        if (request.Answer is not (FactAnswer.Yes or FactAnswer.No or FactAnswer.Ignore or FactAnswer.Withdrawn))
            throw new FactRefusedException(400, "The answer must be yes, no, ignore or withdrawn.");
        if (request.Answer == FactAnswer.Withdrawn && request.Replaces is null)
            throw new FactRefusedException(400, "An undo must name the fact it takes back.");

        await using var conn = await db.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        var region = request.Region;
        var value = string.IsNullOrWhiteSpace(request.Value) ? null : request.Value.Trim();
        var source = "{}";
        if (request.FromFinding is { } findingId)
        {
            // Copy what matters from the finding: the run it belongs to may be deleted tomorrow.
            var finding = await conn.QuerySingleOrDefaultAsync<(long AssetId, string? Region, double? Score, string Tool, string ToolVersion, long RunId)?>(
                new CommandDefinition("""
                    select f.asset_id, f.region::text, f.score::float8, r.tool, r.tool_version, r.id
                      from finding f join run r on r.id = f.run_id where f.id = @findingId
                    """, new { findingId }, tx, cancellationToken: ct));
            if (finding is not { } found) throw new FactRefusedException(400, "No such finding (was its run deleted?).");
            if (found.AssetId != request.AssetId) throw new FactRefusedException(400, "This finding belongs to another asset.");
            region ??= found.Region is null ? null : JsonSerializer.Deserialize<RegionDto>(found.Region, Json);
            source = JsonSerializer.Serialize(new { tool = found.Tool, toolVersion = found.ToolVersion, score = found.Score, run = found.RunId }, Json);
        }

        if (region?.Box is { } box && (Box.FromArray(box) is not { } parsed || parsed.Problem() is not null))
            throw new FactRefusedException(400, "The region is not a box inside the picture.");
        var hasRegion = region is { Box: not null } or { Time: not null };
        if (request.Answer != FactAnswer.Withdrawn)
        {
            if (FactKind.NeedsRegion(request.Kind) && !hasRegion) throw new FactRefusedException(400, "This kind of fact needs a region.");
            if (FactKind.NeedsPerson(request.Kind) != request.PersonId is not null)
                throw new FactRefusedException(400, FactKind.NeedsPerson(request.Kind) ? "This kind of fact needs a person." : "This kind of fact takes no person.");
            if (FactKind.NeedsValue(request.Kind) != (value is not null))
                throw new FactRefusedException(400, FactKind.NeedsValue(request.Kind) ? "This kind of fact must say what (a value)." : "This kind of fact takes no value.");
            if (request.Kind == FactKind.Level && (Levels.Rank(value) is null || request.Answer != FactAnswer.Yes))
                throw new FactRefusedException(400, "A level is one of none, mild, nude, explicit, and the answer is yes.");
        }

        if (request.Replaces is { } replaced)
        {
            var old = await conn.QuerySingleOrDefaultAsync<(long AssetId, string Kind)?>(new CommandDefinition(
                "select asset_id, kind from fact where id = @replaced", new { replaced }, tx, cancellationToken: ct));
            if (old is not { } before) throw new FactRefusedException(400, "The fact to replace does not exist.");
            if (before.AssetId != request.AssetId || before.Kind != request.Kind)
                throw new FactRefusedException(400, "A fact can only replace a fact of the same kind about the same asset.");
        }

        long id;
        try
        {
            id = await conn.ExecuteScalarAsync<long>(new CommandDefinition("""
                insert into fact (uid, asset_id, region, kind, answer, person_id, replaces, source, created_by, value)
                values (gen_random_uuid(), @AssetId, @region::jsonb, @Kind, @Answer, @PersonId, @Replaces, @source::jsonb, @by, @value)
                returning id
                """, new
                {
                    request.AssetId, request.Kind, request.Answer, request.PersonId, request.Replaces, source, value,
                    region = hasRegion ? JsonSerializer.Serialize(region, Json) : null,
                    by = string.IsNullOrWhiteSpace(request.By) ? "unknown" : request.By.Trim(),
                }, tx, cancellationToken: ct));
        }
        catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            throw new FactRefusedException(409, "That fact was already replaced by another one. Look at the newest and try again.");
        }
        catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.ForeignKeyViolation)
        {
            throw new FactRefusedException(400, "No such asset or person.");
        }
        await tx.CommitAsync(ct);

        await ExportPendingAsync(ct);
        return (await ListAsync("where f.id = @id", new { id }, ct)).Single();
    }

    public async Task<IReadOnlyList<FactDto>> ForAssetAsync(long assetId, bool history, CancellationToken ct)
    {
        var facts = await ListAsync("where f.asset_id = @assetId order by f.id", new { assetId }, ct);
        return history ? facts : [.. facts.Where(f => f.IsCurrent)];
    }

    /// <summary>The facts that hold now about any of these assets.</summary>
    public Task<IReadOnlyList<FactDto>> CurrentForAssetsAsync(IReadOnlyCollection<long> assetIds, CancellationToken ct) =>
        ListAsync("""
            where f.asset_id = any(@ids) and f.answer <> 'withdrawn'
              and not exists (select 1 from fact n where n.replaces = f.id)
            order by f.id
            """, new { ids = assetIds.ToArray() }, ct);

    private async Task<IReadOnlyList<FactDto>> ListAsync(string where, object parameters, CancellationToken ct)
    {
        await using var conn = await db.OpenConnectionAsync(ct);
        var rows = await conn.QueryAsync<FactRow>(new CommandDefinition($"{FactSelect} {where}", parameters, cancellationToken: ct));
        return [.. rows.Select(r => r.ToDto())];
    }

    /// <summary>
    /// Writes every fact that is not in the files yet. Called after each new fact and at server start, so a
    /// write that failed (full disk) is made up for later. A crash between writing and noting it can repeat
    /// a line; reading the files skips repeats.
    /// </summary>
    public async Task<int> ExportPendingAsync(CancellationToken ct)
    {
        await _fileLock.WaitAsync(ct);
        try
        {
            await using var conn = await db.OpenConnectionAsync(ct);
            var pending = (await conn.QueryAsync<(long Id, string Line, DateTime At)>(new CommandDefinition("""
                select f.id,
                       (jsonb_build_object(
                           'uid', f.uid, 'sha256', a.sha256, 'region', f.region, 'kind', f.kind, 'answer', f.answer,
                           'person', case when p.id is null then null
                                          else jsonb_build_object('uid', p.uid, 'name', p.name, 'kind', p.kind) end,
                           'replaces', (select o.uid from fact o where o.id = f.replaces),
                           'source', f.source, 'by', f.created_by,
                           'at', to_char(f.created_at at time zone 'UTC', 'YYYY-MM-DD"T"HH24:MI:SS.US"Z"'))
                           || case when f.value is null then '{}'::jsonb else jsonb_build_object('value', f.value) end)::text,
                       f.created_at
                  from fact f join asset a on a.id = f.asset_id left join person p on p.id = f.person_id
                 where not exists (select 1 from fact_export e where e.fact_id = f.id)
                 order by f.id
                """, cancellationToken: ct))).ToList();
            if (pending.Count == 0) return 0;

            Directory.CreateDirectory(_folder);
            foreach (var month in pending.GroupBy(p => p.At.ToUniversalTime().ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture)))
            {
                var file = Path.Combine(_folder, $"facts-{month.Key}.jsonl");
                await using var stream = new FileStream(file, FileMode.Append, FileAccess.Write, FileShare.Read);
                foreach (var fact in month)
                    await stream.WriteAsync(Encoding.UTF8.GetBytes(fact.Line + "\n"), ct);
                stream.Flush(flushToDisk: true);
            }
            await conn.ExecuteAsync(new CommandDefinition(
                "insert into fact_export (fact_id) select unnest(@ids) on conflict do nothing",
                new { ids = pending.Select(p => p.Id).ToArray() }, cancellationToken: ct));
            return pending.Count;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The fact is safe in the database. The file copy is behind and will be made up for at the next try.
            logger.LogError(e, "The facts files in {Folder} could not be written", _folder);
            return -1;
        }
        finally
        {
            _fileLock.Release();
        }
    }

    /// <summary>
    /// Loads the facts files into this database: every fact that is not there yet, with its person and its
    /// "replaces" link. Safe to repeat. An asset this database has not scanned yet is added by its hash alone.
    /// </summary>
    public async Task<FactRestoreDto> RestoreFromFilesAsync(CancellationToken ct)
    {
        int files = 0, lines = 0, added = 0, known = 0, persons = 0, assets = 0;
        await _fileLock.WaitAsync(ct);
        try
        {
            await using var conn = await db.OpenConnectionAsync(ct);
            await using var tx = await conn.BeginTransactionAsync(ct);
            var paths = Directory.Exists(_folder) ? Directory.GetFiles(_folder, "facts-*.jsonl").Order(StringComparer.Ordinal).ToArray() : [];
            foreach (var path in paths)
            {
                files++;
                await foreach (var text in File.ReadLinesAsync(path, ct))
                {
                    if (string.IsNullOrWhiteSpace(text)) continue;
                    lines++;
                    var line = JsonSerializer.Deserialize<Line>(text, Json)
                        ?? throw new FactRefusedException(422, $"{Path.GetFileName(path)}: a line could not be read.");
                    if (await conn.ExecuteScalarAsync<bool>(new CommandDefinition(
                            "select exists (select 1 from fact where uid = @Uid)", new { line.Uid }, tx, cancellationToken: ct)))
                    {
                        known++;
                        continue;
                    }

                    var assetId = await conn.ExecuteScalarAsync<long?>(new CommandDefinition(
                        "select id from asset where sha256 = @Sha256", new { line.Sha256 }, tx, cancellationToken: ct));
                    if (assetId is null)
                    {
                        // The next scan that meets this file fills in its size and type.
                        assetId = await conn.ExecuteScalarAsync<long>(new CommandDefinition(
                            "insert into asset (sha256, size, media_type) values (@Sha256, 0, 'other') returning id",
                            new { line.Sha256 }, tx, cancellationToken: ct));
                        assets++;
                    }

                    long? personId = null;
                    if (line.Person is { } person)
                    {
                        personId = await conn.ExecuteScalarAsync<long?>(new CommandDefinition(
                            "select id from person where uid = @Uid", new { person.Uid }, tx, cancellationToken: ct));
                        if (personId is null)
                        {
                            personId = await conn.ExecuteScalarAsync<long>(new CommandDefinition(
                                "insert into person (uid, name, kind) values (@Uid, @Name, @Kind) returning id", person, tx, cancellationToken: ct));
                            persons++;
                        }
                    }

                    long? replaces = null;
                    if (line.Replaces is { } replacedUid)
                        replaces = await conn.ExecuteScalarAsync<long?>(new CommandDefinition(
                            "select id from fact where uid = @replacedUid", new { replacedUid }, tx, cancellationToken: ct))
                            ?? throw new FactRefusedException(422, $"{Path.GetFileName(path)}: fact {line.Uid} replaces a fact that is not in the files before it.");

                    var id = await conn.ExecuteScalarAsync<long>(new CommandDefinition("""
                        insert into fact (uid, asset_id, region, kind, answer, person_id, replaces, source, created_by, created_at, value)
                        values (@Uid, @assetId, @region::jsonb, @Kind, @Answer, @personId, @replaces, @source::jsonb, @By, @At, @Value)
                        returning id
                        """, new
                        {
                            line.Uid, assetId, line.Kind, line.Answer, personId, replaces, line.By, line.Value,
                            At = DateTime.SpecifyKind(line.At, DateTimeKind.Utc),
                            region = line.Region is null ? null : JsonSerializer.Serialize(line.Region, Json),
                            source = line.Source.ValueKind == JsonValueKind.Object ? line.Source.GetRawText() : "{}",
                        }, tx, cancellationToken: ct));
                    // It came from the files: it is in the files.
                    await conn.ExecuteAsync(new CommandDefinition(
                        "insert into fact_export (fact_id) values (@id)", new { id }, tx, cancellationToken: ct));
                    added++;
                }
            }
            await tx.CommitAsync(ct);
        }
        catch (JsonException e)
        {
            throw new FactRefusedException(422, "A facts file holds a line that is not a fact: " + e.Message);
        }
        finally
        {
            _fileLock.Release();
        }
        return new FactRestoreDto(files, lines, added, known, persons, assets);
    }
}
