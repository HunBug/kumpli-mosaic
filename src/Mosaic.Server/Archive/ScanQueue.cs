using System.Threading.Channels;
using Dapper;
using Mosaic.Contracts;
using Npgsql;

namespace Mosaic.Server.Archive;

/// <summary>Runs scans one after the other in the background.</summary>
public sealed class ScanQueue(NpgsqlDataSource db, IServiceProvider services, ILogger<ScanQueue> logger) : BackgroundService
{
    private readonly Channel<long> _waiting = Channel.CreateUnbounded<long>();

    /// <summary>Called once at server start, before any request: a scan cut off by a stop can simply be started again.</summary>
    public static async Task CloseInterruptedAsync(NpgsqlDataSource db)
    {
        await using var conn = await db.OpenConnectionAsync();
        await conn.ExecuteAsync("""
            update scan set state = 'failed', finished_at = now(), error = 'The server was restarted during the scan.'
             where state in ('waiting', 'running')
            """);
    }

    public async Task<long> EnqueueAsync(string root, string? subPath, CancellationToken ct)
    {
        await using var conn = await db.OpenConnectionAsync(ct);
        var id = await conn.ExecuteScalarAsync<long>(new CommandDefinition(
            "insert into scan (root, sub_path, state) values (@root, @subPath, @state) returning id",
            new { root, subPath = string.IsNullOrWhiteSpace(subPath) ? null : subPath, state = ScanState.Waiting },
            cancellationToken: ct));
        await _waiting.Writer.WriteAsync(id, ct);
        return id;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var scanId in _waiting.Reader.ReadAllAsync(stoppingToken))
        {
            try
            {
                await services.GetRequiredService<ArchiveScanner>().RunAsync(scanId, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception e)
            {
                logger.LogError(e, "Scan {ScanId} ended with an unexpected error", scanId);
            }
        }
    }
}
