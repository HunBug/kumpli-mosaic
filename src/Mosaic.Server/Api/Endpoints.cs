using System.Reflection;
using Dapper;
using Mosaic.Contracts;
using Mosaic.Core;
using Mosaic.Server.Archive;
using Npgsql;

namespace Mosaic.Server.Api;

public static class Endpoints
{
    // One definition of how an asset row becomes an AssetDto, used by every query that lists assets.
    internal const string AssetColumns = """
        a.id as Id, a.sha256 as Sha256, a.size as Size, a.media_type as MediaType,
        coalesce((select regexp_replace(p.rel_path, '^.*/', '') from asset_path p
                   where p.asset_id = a.id order by p.missing_since nulls first, p.id limit 1), '') as FileName,
        a.width as Width, a.height as Height, d.value as BestDate, d.source as BestDateSource,
        coalesce((select case when p.rel_path like '%/%' then regexp_replace(p.rel_path, '/[^/]*$', '') else '' end from asset_path p
                   where p.asset_id = a.id order by p.missing_since nulls first, p.id limit 1), '') as Folder
        """;

    internal const string BestDateJoin = """
        left join lateral (
            select value, source from asset_date
             where asset_id = a.id
             order by array_position(array['metadata', 'filename', 'filesystem'], source) limit 1) d on true
        """;

    public static void MapMosaic(this WebApplication app)
    {
        app.MapGet("/health", async (NpgsqlDataSource db, CancellationToken ct) =>
        {
            var version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "0";
            try
            {
                await using var conn = await db.OpenConnectionAsync(ct);
                await conn.ExecuteScalarAsync<int>(new CommandDefinition("select 1", cancellationToken: ct));
                return Results.Ok(new HealthResponse("ok", true, version));
            }
            catch (Exception e) when (e is NpgsqlException or TimeoutException or InvalidOperationException)
            {
                return Results.Json(new HealthResponse("database unreachable", false, version), statusCode: 503);
            }
        });

        app.MapGet("/roots", (ArchiveRoots roots) =>
            roots.Names.Order(StringComparer.Ordinal)
                .Select(name => new ArchiveRootDto(name, roots.TryGetFolder(name, out var folder) && Directory.Exists(folder))));

        MapScans(app);
        MapAssets(app);
        MapSamples(app);
    }

    private static void MapScans(WebApplication app)
    {
        const string columns = """
            id as Id, root as Root, sub_path as SubPath, state as State, started_at as StartedAt, finished_at as FinishedAt,
            files_seen as FilesSeen, files_new as FilesNew, files_unchanged as FilesUnchanged, files_failed as FilesFailed,
            paths_missing as PathsMissing, error as Error
            """;

        app.MapPost("/scans", async (StartScanRequest request, ArchiveRoots roots, ScanQueue queue, CancellationToken ct) =>
        {
            if (roots.Resolve(request.Root, request.SubPath) is null)
                return Problem(400, "Unknown root, or the path leaves the root.");
            var id = await queue.EnqueueAsync(request.Root, request.SubPath, ct);
            return Results.Accepted($"/scans/{id}", new { id });
        });

        app.MapGet("/scans", async (NpgsqlDataSource db, CancellationToken ct) =>
        {
            await using var conn = await db.OpenConnectionAsync(ct);
            return await conn.QueryAsync<ScanDto>(new CommandDefinition(
                $"select {columns} from scan order by id desc limit 50", cancellationToken: ct));
        });

        app.MapGet("/scans/{id:long}", async (long id, NpgsqlDataSource db, CancellationToken ct) =>
        {
            await using var conn = await db.OpenConnectionAsync(ct);
            var scan = await conn.QuerySingleOrDefaultAsync<ScanDto>(new CommandDefinition(
                $"select {columns} from scan where id = @id", new { id }, cancellationToken: ct));
            return scan is null ? Problem(404, "No such scan.") : Results.Ok(scan);
        });

        app.MapGet("/scans/{id:long}/failures", async (long id, NpgsqlDataSource db, CancellationToken ct) =>
        {
            await using var conn = await db.OpenConnectionAsync(ct);
            return await conn.QueryAsync<ScanFailureDto>(new CommandDefinition(
                "select rel_path as RelPath, reason as Reason from scan_failure where scan_id = @id order by id",
                new { id }, cancellationToken: ct));
        });
    }

    private static void MapAssets(WebApplication app)
    {
        app.MapGet("/assets/{id:long}", async (long id, NpgsqlDataSource db, CancellationToken ct) =>
        {
            await using var conn = await db.OpenConnectionAsync(ct);
            var asset = await conn.QuerySingleOrDefaultAsync<AssetDto>(new CommandDefinition(
                $"select {AssetColumns} from asset a {BestDateJoin} where a.id = @id", new { id }, cancellationToken: ct));
            if (asset is null) return Problem(404, "No such asset.");
            var paths = await conn.QueryAsync<AssetPathDto>(new CommandDefinition(
                "select root as Root, rel_path as RelPath, missing_since as MissingSince from asset_path where asset_id = @id order by id",
                new { id }, cancellationToken: ct));
            var dates = await conn.QueryAsync<AssetDateDto>(new CommandDefinition("""
                select source as Source, value as Value, detail as Detail from asset_date where asset_id = @id
                 order by array_position(array['metadata', 'filename', 'filesystem'], source)
                """, new { id }, cancellationToken: ct));
            var imageError = await conn.ExecuteScalarAsync<string?>(new CommandDefinition(
                "select image_error from asset where id = @id", new { id }, cancellationToken: ct));
            return Results.Ok(new AssetDetailDto(asset, [.. paths], [.. dates], imageError));
        });

        app.MapGet("/assets/{id:long}/image", async (long id, string? size, ImageStore images, CancellationToken ct) =>
        {
            size ??= ImageSize.Thumb;
            if (!ImageStore.IsKnownSize(size)) return Problem(400, "Unknown size.");
            try
            {
                var path = await images.GetAsync(id, size, ct);
                return path is null ? Problem(404, "No such asset.") : Results.File(path, "image/jpeg");
            }
            catch (ImageUnavailableException e)
            {
                return Problem(422, e.Message);
            }
        });

        // The original bytes, for looking at and for tools that need them. Read-only by construction.
        // A small square around a box of the picture: box=x,y,width,height as fractions.
        app.MapGet("/assets/{id:long}/crop", async (long id, string? box, ImageStore images, CancellationToken ct) =>
        {
            var numbers = (box ?? "").Split(',').Select(part =>
                double.TryParse(part, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var value) ? value : double.NaN).ToList();
            if (Mosaic.Core.Box.FromArray(numbers) is not { } region || region.Problem() is not null)
                return Problem(400, "A crop needs box=x,y,width,height as fractions of the picture.");
            try
            {
                var path = await images.CropAsync(id, region, ct);
                return path is null ? Problem(404, "No such asset.") : Results.File(path, "image/jpeg");
            }
            catch (ImageUnavailableException e)
            {
                return Problem(422, e.Message);
            }
        });

        app.MapGet("/assets/{id:long}/original", async (long id, NpgsqlDataSource db, ImageStore images, CancellationToken ct) =>
        {
            await using var conn = await db.OpenConnectionAsync(ct);
            var exists = await conn.ExecuteScalarAsync<bool>(new CommandDefinition(
                "select exists (select 1 from asset where id = @id)", new { id }, cancellationToken: ct));
            if (!exists) return Problem(404, "No such asset.");
            var source = await images.FindSourceAsync(conn, id, ct);
            return source is null
                ? Problem(422, "The original file cannot be reached at any of its known paths.")
                : Results.Stream(ArchiveRoots.OpenRead(source), "application/octet-stream", Path.GetFileName(source), enableRangeProcessing: true);
        });
    }

    private static void MapSamples(WebApplication app)
    {
        const string sampleColumns = """
            s.id as Id, s.name as Name, s.description as Description,
            (select count(*)::int from sample_asset sa where sa.sample_id = s.id) as AssetCount, s.created_at as CreatedAt
            """;

        app.MapPost("/samples", async (CreateSampleRequest request, ArchiveRoots roots, NpgsqlDataSource db, CancellationToken ct) =>
        {
            var name = request.Name?.Trim() ?? "";
            if (name.Length == 0) return Problem(400, "A sample needs a name.");
            if (!roots.TryGetFolder(request.Root, out _)) return Problem(400, "Unknown root.");
            if (request.RandomCount is <= 0) return Problem(400, "The random pick must be at least 1.");
            if (request.MediaType is not null && !MediaType.All.Contains(request.MediaType))
                return Problem(400, "Unknown media type.");

            var prefix = ArchiveScanner.PrefixOf(request.PathPrefix);
            var description = $"{request.Root}/{prefix}" + (request.MediaType is null ? "" : $", {request.MediaType} only")
                + (request.RandomCount is { } n ? $", random pick of {n}" : "");

            await using var conn = await db.OpenConnectionAsync(ct);
            await using var tx = await conn.BeginTransactionAsync(ct);
            long sampleId;
            try
            {
                sampleId = await conn.ExecuteScalarAsync<long>(new CommandDefinition(
                    "insert into sample (name, description) values (@name, @description) returning id",
                    new { name, description }, tx, cancellationToken: ct));
            }
            catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.UniqueViolation)
            {
                return Problem(409, "A sample with this name exists already.");
            }

            // Each asset once, even when the folder holds it twice. Order: random for a pick, else by path.
            var added = await conn.ExecuteAsync(new CommandDefinition("""
                insert into sample_asset (sample_id, asset_id, position)
                select @sampleId, picked.asset_id, (row_number() over (order by picked.first_path))::int
                  from (select found.asset_id, found.first_path
                          from (select p.asset_id, min(p.rel_path) as first_path
                                  from asset_path p join asset a on a.id = p.asset_id
                                 where p.root = @root and starts_with(p.rel_path, @prefix) and p.missing_since is null
                                   and (@mediaType::text is null or a.media_type = @mediaType)
                                 group by p.asset_id) found
                         order by case when @randomCount::int is null then 0 else random() end
                         limit @randomCount) picked
                """, new { sampleId, root = request.Root, prefix, mediaType = request.MediaType, randomCount = request.RandomCount },
                tx, cancellationToken: ct));
            if (added == 0) return Problem(400, "Nothing matches. Was this folder scanned?");
            await tx.CommitAsync(ct);

            var sample = await conn.QuerySingleAsync<SampleDto>(new CommandDefinition(
                $"select {sampleColumns} from sample s where s.id = @sampleId", new { sampleId }, cancellationToken: ct));
            return Results.Created($"/samples/{sampleId}", sample);
        });

        app.MapGet("/samples", async (NpgsqlDataSource db, CancellationToken ct) =>
        {
            await using var conn = await db.OpenConnectionAsync(ct);
            return await conn.QueryAsync<SampleDto>(new CommandDefinition(
                $"select {sampleColumns} from sample s order by s.id desc", cancellationToken: ct));
        });

        app.MapGet("/samples/{id:long}/assets", async (long id, int? offset, int? limit, NpgsqlDataSource db, CancellationToken ct) =>
        {
            var skip = Math.Max(0, offset ?? 0);
            var take = Math.Clamp(limit ?? 500, 1, 5000);
            await using var conn = await db.OpenConnectionAsync(ct);
            var total = await conn.ExecuteScalarAsync<int?>(new CommandDefinition("""
                select (select count(*)::int from sample_asset where sample_id = s.id) from sample s where s.id = @id
                """, new { id }, cancellationToken: ct));
            if (total is null) return Problem(404, "No such sample.");
            var items = await conn.QueryAsync<AssetDto>(new CommandDefinition($"""
                select {AssetColumns}
                  from sample_asset sa join asset a on a.id = sa.asset_id {BestDateJoin}
                 where sa.sample_id = @id order by sa.position offset @skip limit @take
                """, new { id, skip, take }, cancellationToken: ct));
            return Results.Ok(new PageDto<AssetDto>([.. items], total.Value, skip));
        });

        app.MapDelete("/samples/{id:long}", async (long id, NpgsqlDataSource db, CancellationToken ct) =>
        {
            await using var conn = await db.OpenConnectionAsync(ct);
            try
            {
                var deleted = await conn.ExecuteAsync(new CommandDefinition(
                    "delete from sample where id = @id", new { id }, cancellationToken: ct));
                return deleted == 0 ? Problem(404, "No such sample.") : Results.NoContent();
            }
            catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.ForeignKeyViolation)
            {
                return Problem(409, "Runs were made on this sample. Delete those runs first.");
            }
        });
    }

    internal static IResult Problem(int status, string message) => Results.Json(new ErrorResponse(message), statusCode: status);
}
