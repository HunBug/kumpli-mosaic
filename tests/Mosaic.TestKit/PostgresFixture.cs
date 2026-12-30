using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

namespace Mosaic.TestKit;

/// <summary>One real Postgres with pgvector in a throwaway container, shared by the tests of an assembly.</summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    // Every test has its own database and so its own pool of connections; with many tests at once the
    // usual limit of 100 is not enough.
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("pgvector/pgvector:pg18")
        .WithCommand("-c", "max_connections=500").Build();
    private int _counter;

    public async ValueTask InitializeAsync() => await _container.StartAsync();

    public async ValueTask DisposeAsync() => await _container.DisposeAsync();

    /// <summary>A new, empty database, so tests do not see each other's data.</summary>
    public async Task<string> CreateDatabaseAsync()
    {
        var name = "t" + Interlocked.Increment(ref _counter) + "_" + Guid.NewGuid().ToString("N")[..8];
        await using var conn = new NpgsqlConnection(_container.GetConnectionString());
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand($"create database {name}", conn);
        await cmd.ExecuteNonQueryAsync();
        return new NpgsqlConnectionStringBuilder(_container.GetConnectionString()) { Database = name }.ConnectionString;
    }
}
