using System.Net.Http.Headers;
using Mosaic.Worker;

var builder = Host.CreateApplicationBuilder(args);
builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true, reloadOnChange: false);
builder.Configuration.AddEnvironmentVariables();

var options = builder.Configuration.GetSection(WorkerOptions.Section).Get<WorkerOptions>() ?? new WorkerOptions();
if (string.IsNullOrWhiteSpace(options.ToolsDir)) throw new InvalidOperationException("Worker:ToolsDir is not set.");
if (string.IsNullOrWhiteSpace(options.WorkDir)) throw new InvalidOperationException("Worker:WorkDir is not set.");

builder.Services.AddSingleton(options);
builder.Services.AddSingleton(services =>
{
    var http = new HttpClient { BaseAddress = new Uri(options.Server.TrimEnd('/') + "/"), Timeout = TimeSpan.FromMinutes(5) };
    if (!string.IsNullOrEmpty(options.Token))
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", options.Token);
    return new ServerClient(http);
});
builder.Services.AddSingleton<IReadOnlyList<ToolDefinition>>(services =>
{
    var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger("Tools");
    return ToolDefinition.LoadAll(Path.GetFullPath(options.ToolsDir), problem => logger.LogWarning("{Problem}", problem));
});
builder.Services.AddSingleton<RunnerLoop>();
builder.Services.AddHostedService<RunnerService>();

builder.Build().Run();

/// <summary>Keeps the runner going for as long as the program lives.</summary>
internal sealed class RunnerService(RunnerLoop loop) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken) => loop.RunAsync(stoppingToken);

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        await loop.DisposeAsync();
    }
}

/// <summary>Visible to the tests.</summary>
public partial class Program;
