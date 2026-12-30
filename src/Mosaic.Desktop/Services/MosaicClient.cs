using System.Net.Http.Headers;
using System.Net.Http.Json;
using Mosaic.Contracts;

namespace Mosaic.Desktop.Services;

/// <summary>An answer from the server that is not a success, with the server's own words when it gave any.</summary>
public sealed class MosaicApiException(string message) : Exception(message);

/// <summary>The desktop app's only way to the data: the server's API.</summary>
public sealed class MosaicClient(HttpClient http, string serverName)
{
    public string ServerName { get; } = serverName;

    public static HttpClient CreateHttpClient(DesktopSettings settings)
    {
        var http = new HttpClient { BaseAddress = new Uri(settings.Server.TrimEnd('/') + "/"), Timeout = TimeSpan.FromSeconds(60) };
        if (!string.IsNullOrEmpty(settings.Token))
            http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", settings.Token);
        return http;
    }

    public Task<HealthResponse> HealthAsync(CancellationToken ct = default) => GetAsync<HealthResponse>("health", ct, acceptAnyStatus: true);

    public Task<List<ArchiveRootDto>> RootsAsync(CancellationToken ct = default) => GetAsync<List<ArchiveRootDto>>("roots", ct);

    public async Task<ScanDto> StartScanAsync(string root, string? subPath, CancellationToken ct = default)
    {
        var response = await SendAsync(() => http.PostAsJsonAsync("scans", new StartScanRequest(root, subPath), ct));
        await EnsureOkAsync(response, ct);
        return await GetAsync<ScanDto>(response.Headers.Location!.ToString().TrimStart('/'), ct);
    }

    public Task<ScanDto> ScanAsync(long id, CancellationToken ct = default) => GetAsync<ScanDto>($"scans/{id}", ct);

    public Task<List<SampleDto>> SamplesAsync(CancellationToken ct = default) => GetAsync<List<SampleDto>>("samples", ct);

    public async Task<SampleDto> CreateSampleAsync(CreateSampleRequest request, CancellationToken ct = default)
    {
        var response = await SendAsync(() => http.PostAsJsonAsync("samples", request, ct));
        await EnsureOkAsync(response, ct);
        return (await response.Content.ReadFromJsonAsync<SampleDto>(ct))!;
    }

    public async Task DeleteSampleAsync(long id, CancellationToken ct = default) =>
        await EnsureOkAsync(await SendAsync(() => http.DeleteAsync($"samples/{id}", ct)), ct);

    public Task<PageDto<AssetDto>> SampleAssetsAsync(long sampleId, int offset, int limit, CancellationToken ct = default) =>
        GetAsync<PageDto<AssetDto>>($"samples/{sampleId}/assets?offset={offset}&limit={limit}", ct);

    public Task<AssetDetailDto> AssetAsync(long id, CancellationToken ct = default) => GetAsync<AssetDetailDto>($"assets/{id}", ct);

    public async Task<byte[]> ImageAsync(long assetId, string size, CancellationToken ct = default)
    {
        var response = await SendAsync(() => http.GetAsync($"assets/{assetId}/image?size={size}", ct));
        await EnsureOkAsync(response, ct);
        return await response.Content.ReadAsByteArrayAsync(ct);
    }

    public Task<List<ToolInfo>> ToolsAsync(CancellationToken ct = default) => GetAsync<List<ToolInfo>>("tools", ct);

    public Task<List<RunnerDto>> RunnersAsync(CancellationToken ct = default) => GetAsync<List<RunnerDto>>("runners", ct);

    public Task<List<RunDto>> RunsAsync(CancellationToken ct = default) => GetAsync<List<RunDto>>("runs", ct);

    public Task<RunDto> RunAsync(long id, CancellationToken ct = default) => GetAsync<RunDto>($"runs/{id}", ct);

    public async Task<RunDto> CreateRunAsync(CreateRunRequest request, CancellationToken ct = default)
    {
        var response = await SendAsync(() => http.PostAsJsonAsync("runs", request, ct));
        await EnsureOkAsync(response, ct);
        return (await response.Content.ReadFromJsonAsync<RunDto>(ct))!;
    }

    /// <param name="action">stop, resume or retry-failed</param>
    public async Task RunActionAsync(long id, string action, CancellationToken ct = default) =>
        await EnsureOkAsync(await SendAsync(() => http.PostAsync($"runs/{id}/{action}", null, ct)), ct);

    public async Task DeleteRunAsync(long id, CancellationToken ct = default) =>
        await EnsureOkAsync(await SendAsync(() => http.DeleteAsync($"runs/{id}", ct)), ct);

    public Task<List<RunItemDto>> FailedItemsAsync(long runId, CancellationToken ct = default) =>
        GetAsync<List<RunItemDto>>($"runs/{runId}/items?state=failed", ct);

    public Task<List<StoredFindingDto>> FindingsAsync(long runId, CancellationToken ct = default) =>
        GetAsync<List<StoredFindingDto>>($"runs/{runId}/findings", ct);

    public Task<RunComparisonDto> CompareAsync(long first, long second, CancellationToken ct = default) =>
        GetAsync<RunComparisonDto>($"runs/{first}/compare/{second}", ct);

    private async Task<T> GetAsync<T>(string url, CancellationToken ct, bool acceptAnyStatus = false)
    {
        var response = await SendAsync(() => http.GetAsync(url, ct));
        if (!acceptAnyStatus) await EnsureOkAsync(response, ct);
        return await response.Content.ReadFromJsonAsync<T>(ct) ?? throw new MosaicApiException("The server sent an empty answer.");
    }

    private async Task<HttpResponseMessage> SendAsync(Func<Task<HttpResponseMessage>> send)
    {
        try
        {
            return await send();
        }
        catch (HttpRequestException e)
        {
            throw new MosaicApiException($"The server at {ServerName} cannot be reached: {e.Message}");
        }
        catch (TaskCanceledException e) when (e.InnerException is TimeoutException)
        {
            throw new MosaicApiException($"The server at {ServerName} did not answer in time.");
        }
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
            // Not one of our own error answers.
        }
        throw new MosaicApiException(said ?? $"The server answered {(int)response.StatusCode} {response.ReasonPhrase}.");
    }
}
