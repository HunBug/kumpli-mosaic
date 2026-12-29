using System.Security.Cryptography;
using Dapper;
using Mosaic.Contracts;
using Mosaic.Core;
using Npgsql;

namespace Mosaic.Server.Archive;

/// <summary>
/// Learns what is in a folder of the archive without touching it. Unchanged files (same size and
/// change time as last time) cost one directory read and nothing else.
/// </summary>
public sealed class ArchiveScanner(NpgsqlDataSource db, ArchiveRoots roots, ILogger<ArchiveScanner> logger)
{
    private const int ProgressEvery = 50;
    private const long ReadOnceLimit = 64 * 1024 * 1024;

    private sealed record KnownPath(long Id, long Size, DateTime Mtime, bool Missing);

    private sealed class Counters
    {
        public int Seen, New, Unchanged, Failed;
    }

    public async Task RunAsync(long scanId, CancellationToken ct)
    {
        var scan = await ReadScanAsync(scanId, ct);
        try
        {
            var folder = roots.Resolve(scan.Root, scan.SubPath)
                ?? throw new InvalidOperationException($"Unknown root or path outside the root: {scan.Root}/{scan.SubPath}");
            if (!Directory.Exists(folder))
                throw new DirectoryNotFoundException("The folder cannot be reached. Is the archive mounted?");

            await SetStateAsync(scanId, ScanState.Running, null, ct);
            roots.TryGetFolder(scan.Root, out var rootFolder);
            var prefix = PrefixOf(scan.SubPath);
            var known = await LoadKnownAsync(scan.Root, prefix, ct);

            var counters = new Counters();
            var unchanged = new List<long>();

            foreach (var (fullPath, problem) in Walk(folder))
            {
                ct.ThrowIfCancellationRequested();
                var relPath = Path.GetRelativePath(rootFolder, fullPath).Replace(Path.DirectorySeparatorChar, '/');
                counters.Seen++;
                if (problem is not null)
                {
                    await FailAsync(scanId, relPath, problem, counters, ct);
                }
                else
                {
                    try
                    {
                        await OneFileAsync(scanId, scan.Root, relPath, fullPath, known, unchanged, counters, ct);
                    }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                    {
                        await FailAsync(scanId, relPath, e.Message, counters, ct);
                    }
                }

                if (counters.Seen % ProgressEvery == 0)
                {
                    await FlushUnchangedAsync(scanId, unchanged, ct);
                    await WriteCountersAsync(scanId, counters, ct);
                }
            }

            await FlushUnchangedAsync(scanId, unchanged, ct);
            var missing = await MarkMissingAsync(scanId, scan.Root, prefix, ct);
            await WriteCountersAsync(scanId, counters, ct);
            await using var conn = await db.OpenConnectionAsync(ct);
            await conn.ExecuteAsync(new CommandDefinition(
                "update scan set state = @state, finished_at = now(), paths_missing = @missing where id = @scanId",
                new { state = ScanState.Done, missing, scanId }, cancellationToken: ct));
            logger.LogInformation("Scan {ScanId} done: {Seen} seen, {New} new, {Unchanged} unchanged, {Failed} failed, {Missing} missing",
                scanId, counters.Seen, counters.New, counters.Unchanged, counters.Failed, missing);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            logger.LogError(e, "Scan {ScanId} failed", scanId);
            await SetStateAsync(scanId, ScanState.Failed, e.Message, CancellationToken.None);
        }
        catch (OperationCanceledException)
        {
            await SetStateAsync(scanId, ScanState.Failed, "Stopped before it finished.", CancellationToken.None);
            throw;
        }
    }

    private async Task OneFileAsync(long scanId, string root, string relPath, string fullPath,
        Dictionary<string, KnownPath> known, List<long> unchanged, Counters counters, CancellationToken ct)
    {
        var info = new FileInfo(fullPath);
        var size = info.Length;
        var mtime = TrimToMicroseconds(info.LastWriteTimeUtc);

        if (known.TryGetValue(relPath, out var before) && !before.Missing && before.Size == size && before.Mtime == mtime)
        {
            unchanged.Add(before.Id);
            counters.Unchanged++;
            return;
        }

        var mediaType = MediaType.FromFileName(relPath);
        string sha256;
        byte[]? content = null;
        await using (var stream = ArchiveRoots.OpenRead(fullPath))
        {
            if (mediaType == MediaType.Photo && size <= ReadOnceLimit)
            {
                // A photo is needed three times (hash, metadata, size). Over a network mount one read is much faster.
                content = new byte[size];
                await stream.ReadExactlyAsync(content, ct);
                sha256 = Convert.ToHexStringLower(SHA256.HashData(content));
            }
            else
            {
                sha256 = Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, ct));
            }
        }
        var facts = await Task.Run(() => FileFactsReader.Read(fullPath, mediaType, mtime, content), ct);

        await using var conn = await db.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        var assetId = await conn.ExecuteScalarAsync<long>(new CommandDefinition("""
            insert into asset (sha256, size, media_type, width, height, image_error)
            values (@sha256, @size, @mediaType, @Width, @Height, @ImageError)
            on conflict (sha256) do update
               set size = excluded.size, media_type = excluded.media_type,
                   width = coalesce(excluded.width, asset.width), height = coalesce(excluded.height, asset.height),
                   image_error = excluded.image_error
            returning id
            """, new { sha256, size, mediaType, facts.Width, facts.Height, facts.ImageError }, tx, cancellationToken: ct));
        await conn.ExecuteAsync(new CommandDefinition("""
            insert into asset_path (asset_id, root, rel_path, size, mtime, last_seen_scan)
            values (@assetId, @root, @relPath, @size, @mtime, @scanId)
            on conflict (root, rel_path) do update
               set asset_id = excluded.asset_id, size = excluded.size, mtime = excluded.mtime,
                   last_seen_scan = excluded.last_seen_scan, missing_since = null
            """, new { assetId, root, relPath, size, mtime, scanId }, tx, cancellationToken: ct));
        foreach (var (source, value, detail) in facts.Dates)
            await conn.ExecuteAsync(new CommandDefinition("""
                insert into asset_date (asset_id, source, value, detail) values (@assetId, @source, @value, @detail)
                on conflict (asset_id, source) do update set value = excluded.value, detail = excluded.detail
                """, new { assetId, source, value, detail }, tx, cancellationToken: ct));
        if (facts.ImageError is not null)
            await conn.ExecuteAsync(new CommandDefinition(
                "insert into scan_failure (scan_id, rel_path, reason) values (@scanId, @relPath, @reason)",
                new { scanId, relPath, reason = "The picture cannot be decoded: " + facts.ImageError }, tx, cancellationToken: ct));
        await tx.CommitAsync(ct);

        counters.New++;
        if (facts.ImageError is not null) counters.Failed++;
    }

    /// <summary>Every file below a folder, depth first. Folders reached through a link are not followed.</summary>
    private static IEnumerable<(string FullPath, string? Problem)> Walk(string folder)
    {
        var pending = new Stack<string>();
        pending.Push(folder);
        while (pending.Count > 0)
        {
            var current = pending.Pop();
            List<FileSystemInfo> entries;
            string? problem = null;
            try
            {
                entries = [.. new DirectoryInfo(current).EnumerateFileSystemInfos().OrderBy(e => e.Name, StringComparer.Ordinal)];
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                entries = [];
                problem = e.Message;
            }
            if (problem is not null)
            {
                yield return (current, "The folder cannot be read: " + problem);
                continue;
            }
            foreach (var entry in entries)
            {
                var isLink = entry.LinkTarget is not null;
                if (entry is DirectoryInfo)
                {
                    if (!isLink) pending.Push(entry.FullName);
                }
                else if (isLink && !File.Exists(entry.FullName))
                {
                    yield return (entry.FullName, "The link points to a file that does not exist.");
                }
                else
                {
                    yield return (entry.FullName, null);
                }
            }
        }
    }

    private async Task FailAsync(long scanId, string relPath, string reason, Counters counters, CancellationToken ct)
    {
        counters.Failed++;
        await using var conn = await db.OpenConnectionAsync(ct);
        await conn.ExecuteAsync(new CommandDefinition(
            "insert into scan_failure (scan_id, rel_path, reason) values (@scanId, @relPath, @reason)",
            new { scanId, relPath, reason }, cancellationToken: ct));
    }

    private async Task<Dictionary<string, KnownPath>> LoadKnownAsync(string root, string prefix, CancellationToken ct)
    {
        await using var conn = await db.OpenConnectionAsync(ct);
        var rows = await conn.QueryAsync<(long Id, string RelPath, long Size, DateTime Mtime, bool Missing)>(new CommandDefinition("""
            select id, rel_path, size, mtime, missing_since is not null
              from asset_path where root = @root and starts_with(rel_path, @prefix)
            """, new { root, prefix }, cancellationToken: ct));
        return rows.ToDictionary(r => r.RelPath, r => new KnownPath(r.Id, r.Size, TrimToMicroseconds(r.Mtime.ToUniversalTime()), r.Missing),
            StringComparer.Ordinal);
    }

    private async Task FlushUnchangedAsync(long scanId, List<long> ids, CancellationToken ct)
    {
        if (ids.Count == 0) return;
        await using var conn = await db.OpenConnectionAsync(ct);
        await conn.ExecuteAsync(new CommandDefinition(
            "update asset_path set last_seen_scan = @scanId where id = any(@ids)",
            new { scanId, ids = ids.ToArray() }, cancellationToken: ct));
        ids.Clear();
    }

    private async Task<int> MarkMissingAsync(long scanId, string root, string prefix, CancellationToken ct)
    {
        await using var conn = await db.OpenConnectionAsync(ct);
        return await conn.ExecuteAsync(new CommandDefinition("""
            update asset_path set missing_since = now()
             where root = @root and starts_with(rel_path, @prefix)
               and missing_since is null and last_seen_scan is distinct from @scanId
            """, new { scanId, root, prefix }, cancellationToken: ct));
    }

    private async Task WriteCountersAsync(long scanId, Counters c, CancellationToken ct)
    {
        await using var conn = await db.OpenConnectionAsync(ct);
        await conn.ExecuteAsync(new CommandDefinition("""
            update scan set files_seen = @Seen, files_new = @New, files_unchanged = @Unchanged, files_failed = @Failed
             where id = @scanId
            """, new { scanId, c.Seen, c.New, c.Unchanged, c.Failed }, cancellationToken: ct));
    }

    private async Task SetStateAsync(long scanId, string state, string? error, CancellationToken ct)
    {
        await using var conn = await db.OpenConnectionAsync(ct);
        await conn.ExecuteAsync(new CommandDefinition("""
            update scan set state = @state, error = @error,
                   finished_at = case when @state in ('done', 'failed') then now() else finished_at end
             where id = @scanId
            """, new { scanId, state, error }, cancellationToken: ct));
    }

    private async Task<(string Root, string? SubPath)> ReadScanAsync(long scanId, CancellationToken ct)
    {
        await using var conn = await db.OpenConnectionAsync(ct);
        return await conn.QuerySingleAsync<(string, string?)>(new CommandDefinition(
            "select root, sub_path from scan where id = @scanId", new { scanId }, cancellationToken: ct));
    }

    /// <summary>"2004" covers "2004/a.jpg" but not "2004b/a.jpg".</summary>
    public static string PrefixOf(string? subPath)
    {
        var trimmed = (subPath ?? "").Replace('\\', '/').Trim('/');
        return trimmed.Length == 0 ? "" : trimmed + "/";
    }

    // Postgres keeps microseconds; .NET has 100 ns ticks. Compare like with like.
    private static DateTime TrimToMicroseconds(DateTime value) => new(value.Ticks - value.Ticks % 10, DateTimeKind.Utc);
}
