using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Mosaic.Contracts;

namespace Mosaic.TestKit;

/// <summary>The real server, in memory, on its own empty database and its own derived folder.</summary>
public sealed class MosaicApp : WebApplicationFactory<Program>
{
    private readonly Dictionary<string, string?> _settings;

    public string DerivedDir { get; }
    public string FactsDir { get; }

    private MosaicApp(string connectionString, IReadOnlyDictionary<string, string> roots, string? apiToken,
        IReadOnlyDictionary<string, string>? more)
    {
        DerivedDir = Fixtures.NewTempFolder("derived");
        FactsDir = Fixtures.NewTempFolder("facts");
        _settings = new Dictionary<string, string?>
        {
            ["Mosaic:Database"] = connectionString,
            ["Mosaic:DerivedDir"] = DerivedDir,
            ["Mosaic:FactsDir"] = FactsDir,
            ["Mosaic:ApiToken"] = apiToken,
            ["Logging:LogLevel:Default"] = "Warning",
            ["Logging:LogLevel:Mosaic.Server"] = "Error",
        };
        foreach (var (name, folder) in roots) _settings["Mosaic:ArchiveRoots:" + name] = folder;
        foreach (var (key, value) in more ?? new Dictionary<string, string>()) _settings[key] = value;
    }

    public static async Task<MosaicApp> StartAsync(PostgresFixture postgres, string? archive = null, string? apiToken = null,
        string? connectionString = null, IReadOnlyDictionary<string, string>? settings = null)
    {
        var roots = new Dictionary<string, string> { ["fixtures"] = archive ?? Fixtures.Archive };
        return new MosaicApp(connectionString ?? await postgres.CreateDatabaseAsync(), roots, apiToken, settings);
    }

    public string ConnectionString => _settings["Mosaic:Database"]!;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        foreach (var (key, value) in _settings) builder.UseSetting(key, value);
    }

    /// <summary>Scans the fixtures root (or a folder below it) and waits until the scan has ended.</summary>
    public async Task<ScanDto> ScanAsync(string? subPath = null, HttpClient? client = null)
    {
        client ??= CreateClient();
        var response = await client.PostAsJsonAsync("/scans", new StartScanRequest("fixtures", subPath));
        response.EnsureSuccessStatusCode();
        var location = response.Headers.Location!;
        for (var i = 0; i < 600; i++)
        {
            var scan = (await client.GetFromJsonAsync<ScanDto>(location))!;
            if (scan.State is ScanState.Done or ScanState.Failed) return scan;
            await Task.Delay(50);
        }
        throw new TimeoutException("The scan did not end in 30 seconds.");
    }
}
