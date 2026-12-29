using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Mosaic.Contracts;
using Mosaic.TestKit;

namespace Mosaic.Server.Tests;

public class HealthTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Health_says_ok_when_the_database_answers()
    {
        await using var app = await MosaicApp.StartAsync(postgres);
        var health = await app.CreateClient().GetFromJsonAsync<HealthResponse>("/health");
        Assert.Equal(new HealthResponse("ok", true, health!.Version), health);
    }

    [Fact]
    public async Task Health_says_so_when_the_database_is_gone()
    {
        var connectionString = (await postgres.CreateDatabaseAsync()).Replace("Database=", "Timeout=2;Database=");
        await using var app = await MosaicApp.StartAsync(postgres, connectionString: connectionString);
        var client = app.CreateClient();
        Assert.True((await client.GetFromJsonAsync<HealthResponse>("/health"))!.Database);

        // Take the database away under the running server.
        await using (var admin = new Npgsql.NpgsqlConnection(new Npgsql.NpgsqlConnectionStringBuilder(connectionString) { Database = "postgres" }.ConnectionString))
        {
            await admin.OpenAsync();
            var name = new Npgsql.NpgsqlConnectionStringBuilder(connectionString).Database;
            await using var drop = new Npgsql.NpgsqlCommand($"drop database {name} with (force)", admin);
            await drop.ExecuteNonQueryAsync();
        }

        var response = await client.GetAsync("/health");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.False((await response.Content.ReadFromJsonAsync<HealthResponse>())!.Database);
    }

    [Fact]
    public async Task With_a_token_set_only_health_is_open()
    {
        await using var app = await MosaicApp.StartAsync(postgres, apiToken: "s3cret");
        var client = app.CreateClient();

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/roots")).StatusCode);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "wrong");
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/roots")).StatusCode);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "s3cret");
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/roots")).StatusCode);
    }
}

public class IsolationTests(PostgresFixture postgres)
{
    [Fact]
    public async Task A_test_server_knows_only_the_made_up_archive()
    {
        // appsettings.Local.json on a developer's machine names the real archive. Tests must not see it.
        await using var app = await MosaicApp.StartAsync(postgres);
        var roots = await app.CreateClient().GetFromJsonAsync<List<ArchiveRootDto>>("/roots");
        Assert.Equal(["fixtures"], roots!.Select(root => root.Name));
    }
}
