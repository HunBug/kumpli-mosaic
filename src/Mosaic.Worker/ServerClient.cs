using System.Net;
using System.Net.Http.Json;
using Mosaic.Contracts;

namespace Mosaic.Worker;

/// <summary>The server said no, in its own words.</summary>
public sealed class ServerRefusedException(HttpStatusCode status, string message) : Exception(message)
{
    public HttpStatusCode Status { get; } = status;
}

/// <summary>The worker's only way to the data: the server's API. No database, no archive mount.</summary>
public sealed class ServerClient(HttpClient http)
{
    public async Task HelloAsync(string name, IReadOnlyList<ToolInfo> tools, object info, CancellationToken ct) =>
        await EnsureOkAsync(await http.PostAsJsonAsync("runners/hello",
            new RunnerHelloRequest(name, tools, System.Text.Json.JsonSerializer.SerializeToElement(info)), ct), ct);

    public async Task<IReadOnlyList<WorkItem>> LeaseAsync(string runner, int max, IReadOnlyList<string>? tools, CancellationToken ct)
    {
        var response = await http.PostAsJsonAsync("work/lease", new LeaseRequest(runner, max, tools), ct);
        await EnsureOkAsync(response, ct);
        return await response.Content.ReadFromJsonAsync<List<WorkItem>>(ct) ?? [];
    }

    /// <summary>False when the server no longer wants this result (the run is gone, or the item went to another runner).</summary>
    public async Task<bool> SendResultAsync(WorkResult result, CancellationToken ct)
    {
        var response = await http.PostAsJsonAsync("work/result", result, ct);
        if (response.StatusCode is HttpStatusCode.Conflict or HttpStatusCode.Gone or HttpStatusCode.UnprocessableEntity) return false;
        await EnsureOkAsync(response, ct);
        return true;
    }

    /// <summary>Fetches what a tool needs of an asset into a folder: photos upright as JPEG, everything else as it is.</summary>
    public async Task<string> DownloadAsync(WorkItem item, string folder, CancellationToken ct)
    {
        var isPhoto = item.MediaType == "photo";
        var url = isPhoto ? $"assets/{item.AssetId}/image?size={ImageSize.Work}" : $"assets/{item.AssetId}/original";
        using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
        await EnsureOkAsync(response, ct);

        var ending = isPhoto ? ".jpg" : Path.GetExtension(response.Content.Headers.ContentDisposition?.FileNameStar
            ?? response.Content.Headers.ContentDisposition?.FileName?.Trim('"') ?? "");
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, item.Sha256 + ending.ToLowerInvariant());
        await using var target = new FileStream(file, FileMode.Create, FileAccess.Write, FileShare.None);
        await response.Content.CopyToAsync(target, ct);
        return file;
    }

    private static async Task EnsureOkAsync(HttpResponseMessage response, CancellationToken ct)
    {
        if (response.IsSuccessStatusCode) return;
        string? said = null;
        try
        {
            said = (await response.Content.ReadFromJsonAsync<ErrorResponse>(ct))?.Error;
        }
        catch (Exception e) when (e is System.Text.Json.JsonException or NotSupportedException)
        {
            // Not one of the server's own error answers.
        }
        throw new ServerRefusedException(response.StatusCode, said ?? $"The server answered {(int)response.StatusCode}.");
    }
}
