using System.Net.Http.Headers;
using System.Net.Http.Json;
using Mosaic.Contracts;

namespace Mosaic.Desktop.Services;

/// <summary>An answer from the server that is not a success, with the server's own words when it gave any.</summary>
public sealed class MosaicApiException(string message) : Exception(message);

/// <summary>The desktop app's only way to the data: the server's API.</summary>
public sealed class MosaicClient(HttpClient http, string serverName, string? user = null)
{
    public string ServerName { get; } = serverName;

    /// <summary>Who is sitting at this app. Written into every fact made here.</summary>
    public string User { get; } = string.IsNullOrWhiteSpace(user) ? Environment.UserName : user.Trim();

    public static HttpClient CreateHttpClient(DesktopSettings settings)
    {
        // Long on purpose: grouping a very big run is one request of a minute or more. Whether the server is
        // there at all is asked with a short patience of its own (HealthAsync).
        var http = new HttpClient { BaseAddress = new Uri(settings.Server.TrimEnd('/') + "/"), Timeout = TimeSpan.FromMinutes(15) };
        if (!string.IsNullOrEmpty(settings.Token))
            http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", settings.Token);
        return http;
    }

    public async Task<HealthResponse> HealthAsync(CancellationToken ct = default)
    {
        using var patience = CancellationTokenSource.CreateLinkedTokenSource(ct);
        patience.CancelAfter(TimeSpan.FromSeconds(15));
        try
        {
            return await GetAsync<HealthResponse>("health", patience.Token, acceptAnyStatus: true);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new MosaicApiException($"The server at {ServerName} did not answer in time.");
        }
    }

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

    public Task<List<string>> DefaultToolsAsync(CancellationToken ct = default) => GetAsync<List<string>>("settings/default-tools", ct);

    public async Task SetDefaultToolsAsync(IReadOnlyList<string> tools, CancellationToken ct = default) =>
        await EnsureOkAsync(await SendAsync(() => http.PutAsJsonAsync("settings/default-tools", tools, ct)), ct);

    /// <summary>What a person has said about one file and still holds.</summary>
    public Task<List<FactDto>> FactsAsync(long assetId, CancellationToken ct = default) => GetAsync<List<FactDto>>($"assets/{assetId}/facts", ct);

    /// <summary>"Where else is this person?": the faces of a run that look like the person's named faces, the likeliest first.</summary>
    public Task<List<LooksLikeDto>> LooksLikeAsync(long runId, long personId, CancellationToken ct = default) =>
        GetAsync<List<LooksLikeDto>>($"runs/{runId}/looks-like/{personId}", ct);

    /// <summary>For every person: how many faces of the run look like them and still wait. One question for all.</summary>
    public Task<List<OpenCountDto>> OpenCountsAsync(long runId, double minSize, CancellationToken ct = default) =>
        GetAsync<List<OpenCountDto>>(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"runs/{runId}/looks-like?minSize={minSize}"), ct);

    /// <summary>"Who is this?": every person with named faces, the one this finding looks most like first.</summary>
    public Task<List<WhoDto>> WhoAsync(long findingId, CancellationToken ct = default) =>
        GetAsync<List<WhoDto>>($"findings/{findingId}/who?limit=200&maxDistance=2", ct);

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

    /// <summary>Makes this run the one the views use (true), or takes that away from it (false).</summary>
    public async Task PromoteRunAsync(long id, bool promote, CancellationToken ct = default) =>
        await EnsureOkAsync(await SendAsync(() => http.PostAsync($"runs/{id}/{(promote ? "promote" : "demote")}", null, ct)), ct);

    /// <summary>What the views show in a picture: facts first, then the guesses of the run the views use.</summary>
    public Task<List<ReviewItemDto>> SeenAsync(long assetId, CancellationToken ct = default) => GetAsync<List<ReviewItemDto>>($"assets/{assetId}/seen", ct);

    public async Task DeleteRunAsync(long id, CancellationToken ct = default) =>
        await EnsureOkAsync(await SendAsync(() => http.DeleteAsync($"runs/{id}", ct)), ct);

    public Task<List<RunItemDto>> FailedItemsAsync(long runId, CancellationToken ct = default) =>
        GetAsync<List<RunItemDto>>($"runs/{runId}/items?state=failed", ct);

    public Task<List<StoredFindingDto>> FindingsAsync(long runId, CancellationToken ct = default) =>
        GetAsync<List<StoredFindingDto>>($"runs/{runId}/findings", ct);

    public Task<RunComparisonDto> CompareAsync(long first, long second, CancellationToken ct = default) =>
        GetAsync<RunComparisonDto>($"runs/{first}/compare/{second}", ct);

    public Task<RunScoreDto> ScoreAsync(long runId, CancellationToken ct = default) => GetAsync<RunScoreDto>($"runs/{runId}/score", ct);

    /// <param name="grouping">The grouping whose groups the faces carry. Null: the newest.</param>
    /// <param name="against">A second grouping: faces the two put differently are marked.</param>
    public Task<RunReviewDto> ReviewAsync(long runId, long? grouping = null, long? against = null, CancellationToken ct = default) =>
        GetAsync<RunReviewDto>($"runs/{runId}/review?" + (grouping is { } g ? $"grouping={g}&" : "") + (against is { } a ? $"against={a}" : ""), ct);

    /// <summary>Every grouping made of a run, the newest first, with its numbers.</summary>
    public Task<List<GroupingDto>> GroupingsAsync(long runId, CancellationToken ct = default) => GetAsync<List<GroupingDto>>($"runs/{runId}/groupings", ct);

    /// <summary>Groups the faces of a run by their embeddings. The result is a run of its own; the review of the run then carries the groups.</summary>
    public async Task<GroupingDto> GroupAsync(long runId, GroupRequest? request = null, CancellationToken ct = default)
    {
        var response = await SendAsync(() => http.PostAsJsonAsync($"runs/{runId}/group", request ?? new GroupRequest(), ct));
        await EnsureOkAsync(response, ct);
        return (await response.Content.ReadFromJsonAsync<GroupingDto>(ct))!;
    }

    /// <summary>What either of two runs found, each place with what a person said about it.</summary>
    public Task<RunReviewDto> ReviewPairAsync(long first, long second, CancellationToken ct = default) =>
        GetAsync<RunReviewDto>($"runs/{first}/compare/{second}/review", ct);

    public async Task<byte[]> CropAsync(long assetId, IReadOnlyList<double> box, CancellationToken ct = default)
    {
        var numbers = string.Join(',', box.Select(value => value.ToString("R", System.Globalization.CultureInfo.InvariantCulture)));
        var response = await SendAsync(() => http.GetAsync($"assets/{assetId}/crop?box={numbers}", ct));
        await EnsureOkAsync(response, ct);
        return await response.Content.ReadAsByteArrayAsync(ct);
    }

    /// <summary>A sample's photos with the level a person gave each and what every tool said of it.</summary>
    public Task<LabelSheetDto> LabelSheetAsync(long sampleId, CancellationToken ct = default) => GetAsync<LabelSheetDto>($"samples/{sampleId}/labels", ct);

    /// <summary>The labelled boxes the tools found in one photo, and what a person said of boxes in it.</summary>
    public Task<LabelBoxesDto> LabelBoxesAsync(long sampleId, long assetId, CancellationToken ct = default) =>
        GetAsync<LabelBoxesDto>($"samples/{sampleId}/labels/{assetId}", ct);

    /// <summary>Trains our own level model on the levels given and lets it say its level of every photo of the sample.</summary>
    public async Task<LabelTrainDto> TrainLevelsAsync(long sampleId, CancellationToken ct = default)
    {
        var response = await SendAsync(() => http.PostAsync($"samples/{sampleId}/labels/train", null, ct));
        await EnsureOkAsync(response, ct);
        return (await response.Content.ReadFromJsonAsync<LabelTrainDto>(ct))!;
    }

    /// <summary>The photos of the sample without a level, the most useful to judge first.</summary>
    public Task<List<long>> UsefulFirstAsync(long sampleId, CancellationToken ct = default) =>
        GetAsync<List<long>>($"samples/{sampleId}/labels/useful", ct);

    /// <summary>How each tool's labelled boxes stand against what a person said, over the sample.</summary>
    public Task<List<LabelBoxScoreDto>> LabelBoxScoresAsync(long sampleId, CancellationToken ct = default) =>
        GetAsync<List<LabelBoxScoreDto>>($"samples/{sampleId}/labels/box-score", ct);

    public Task<List<PersonDto>> PersonsAsync(CancellationToken ct = default) => GetAsync<List<PersonDto>>("persons", ct);

    public async Task<PersonDto> CreatePersonAsync(string name, CancellationToken ct = default)
    {
        var response = await SendAsync(() => http.PostAsJsonAsync("persons", new CreatePersonRequest(name), ct));
        await EnsureOkAsync(response, ct);
        return (await response.Content.ReadFromJsonAsync<PersonDto>(ct))!;
    }

    /// <summary>States a fact as the person at this app.</summary>
    public async Task<FactDto> AddFactAsync(CreateFactRequest request, CancellationToken ct = default)
    {
        var response = await SendAsync(() => http.PostAsJsonAsync("facts", request with { By = User }, ct));
        await EnsureOkAsync(response, ct);
        return (await response.Content.ReadFromJsonAsync<FactDto>(ct))!;
    }

    /// <summary>Takes a fact back. Nothing is removed: the undo is a fact too.</summary>
    public async Task WithdrawFactAsync(long factId, CancellationToken ct = default) =>
        await EnsureOkAsync(await SendAsync(() => http.PostAsync($"facts/{factId}/withdraw?by={Uri.EscapeDataString(User)}", null, ct)), ct);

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
