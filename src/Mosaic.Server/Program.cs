using System.Security.Cryptography;
using System.Text;
using Mosaic.Server;
using Mosaic.Server.Api;
using Mosaic.Server.Archive;
using Mosaic.Server.Data;
using Npgsql;

var builder = WebApplication.CreateBuilder(args);

// Machine-specific settings (real archive paths, tokens) live in a file that git ignores.
// Tests must never see them: a test run only knows the made-up archive.
if (!builder.Environment.IsEnvironment("Testing"))
    builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true, reloadOnChange: false);
builder.Configuration.AddEnvironmentVariables();

builder.Services.Configure<MosaicOptions>(builder.Configuration.GetSection(MosaicOptions.Section));
var options = builder.Configuration.GetSection(MosaicOptions.Section).Get<MosaicOptions>() ?? new MosaicOptions();
if (string.IsNullOrWhiteSpace(options.Database)) throw new InvalidOperationException("Mosaic:Database is not set.");
if (string.IsNullOrWhiteSpace(options.DerivedDir)) throw new InvalidOperationException("Mosaic:DerivedDir is not set.");
if (string.IsNullOrWhiteSpace(options.FactsDir)) throw new InvalidOperationException("Mosaic:FactsDir is not set.");

var derived = Path.GetFullPath(options.DerivedDir) + Path.DirectorySeparatorChar;
var factsDir = Path.GetFullPath(options.FactsDir) + Path.DirectorySeparatorChar;
foreach (var (name, folder) in options.ArchiveRoots)
    if (factsDir.StartsWith(Path.GetFullPath(folder) + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        throw new InvalidOperationException($"Mosaic:FactsDir is inside the archive root '{name}'. Mosaic never writes into the archive.");
foreach (var (name, folder) in options.ArchiveRoots)
    if (derived.StartsWith(Path.GetFullPath(folder) + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        throw new InvalidOperationException($"Mosaic:DerivedDir is inside the archive root '{name}'. Mosaic never writes into the archive.");

builder.Services.AddSingleton(NpgsqlDataSource.Create(options.Database));
builder.Services.AddSingleton<ArchiveRoots>();
builder.Services.AddSingleton<ArchiveScanner>();
builder.Services.AddSingleton<ImageStore>();
builder.Services.AddSingleton<ScanQueue>();
builder.Services.AddSingleton<Mosaic.Server.Runs.WorkQueue>();
builder.Services.AddSingleton<Mosaic.Server.Facts.FactStore>();
builder.Services.AddHostedService(services => services.GetRequiredService<ScanQueue>());

var app = builder.Build();

Dapper.DefaultTypeMap.MatchNamesWithUnderscores = true;
Database.Migrate(options.Database, app.Logger);
await ScanQueue.CloseInterruptedAsync(app.Services.GetRequiredService<NpgsqlDataSource>());
// Facts whose file copy failed last time (a full disk, say) are written now.
await app.Services.GetRequiredService<Mosaic.Server.Facts.FactStore>().ExportPendingAsync(CancellationToken.None);

if (string.IsNullOrEmpty(options.ApiToken))
{
    app.Logger.LogWarning("Mosaic:ApiToken is not set: the API is open to everyone who can reach this port.");
}
else
{
    var expected = Encoding.UTF8.GetBytes("Bearer " + options.ApiToken);
    app.Use(async (context, next) =>
    {
        var given = Encoding.UTF8.GetBytes(context.Request.Headers.Authorization.ToString());
        if (context.Request.Path == "/health" || CryptographicOperations.FixedTimeEquals(given, expected))
        {
            await next(context);
            return;
        }
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        await context.Response.WriteAsJsonAsync(new Mosaic.Contracts.ErrorResponse("A valid token is needed."));
    });
}

app.MapMosaic();
app.MapRuns();
app.MapFacts();
app.MapLabels();
app.Run();

/// <summary>Visible to the tests.</summary>
public partial class Program;
