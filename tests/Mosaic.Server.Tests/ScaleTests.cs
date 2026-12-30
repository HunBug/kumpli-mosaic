using System.Diagnostics;
using System.Globalization;
using System.Net.Http.Json;
using Mosaic.Contracts;
using Mosaic.TestKit;

namespace Mosaic.Server.Tests;

/// <summary>
/// How the server holds up with a big run. Not part of the usual test run: it takes minutes. Start it with
///   MOSAIC_SCALE_FACES=100000 scripts/dev test
/// The numbers go to the test output and to data/scale.txt. The faces are made up: people are points on a
/// sphere, a face of a person is that point with some noise, so "looks like" and grouping have work to do.
/// </summary>
public class ScaleTests(PostgresFixture postgres)
{
    [Fact]
    public async Task A_big_run_in_numbers()
    {
        var Faces = ScaleData.Faces;
        if (Faces == 0) return;   // only on purpose: see the summary above
        await using var app = await MosaicApp.StartAsync(postgres);
        var client = app.CreateClient();
        client.Timeout = TimeSpan.FromMinutes(30);
        await client.GetAsync("/health");   // the database is made by the first call
        var lines = new List<string> { string.Create(CultureInfo.InvariantCulture, $"{DateTime.Now:yyyy-MM-dd HH:mm}  {Faces} faces, {Faces / 5} photos, {Math.Max(20, Faces / 300)} people, 2 % named, {Environment.GetEnvironmentVariable("MOSAIC_SCALE_DIMS") ?? "128"} numbers a face") };
        async Task<T> TimedAsync<T>(string what, Func<Task<T>> action, Func<T, string> said)
        {
            var watch = Stopwatch.StartNew();
            var result = await action();
            lines.Add(string.Create(CultureInfo.InvariantCulture, $"  {watch.Elapsed.TotalSeconds,7:0.00} s  {what}: {said(result)}"));
            return result;
        }
        var (run, person) = await TimedAsync("made the data", () => ScaleData.FillAsync(app.ConnectionString, Faces, Math.Max(20, Faces / 300)), r => $"run {r.Run}");

        foreach (var step in Steps(client, run, person)) await TimedAsync(step.What, step.Action, text => text);

        var report = string.Join('\n', lines);
        TestContext.Current.TestOutputHelper?.WriteLine(report);
        var folder = Path.Combine(Fixtures.RepoRoot(), "data");
        Directory.CreateDirectory(folder);
        await File.AppendAllTextAsync(Path.Combine(folder, "scale.txt"), report + "\n\n");
    }

    private static IEnumerable<(string What, Func<Task<string>> Action)> Steps(HttpClient client, long run, long person)
    {
        yield return ("review, everything", async () =>
        {
            var bytes = await client.GetByteArrayAsync($"/runs/{run}/review");
            return string.Create(CultureInfo.InvariantCulture, $"{bytes.Length / 1048576.0:0.0} MB");
        });
        yield return ("review, first page of 200 to do", async () =>
        {
            var page = (await client.GetFromJsonAsync<RunReviewDto>($"/runs/{run}/review?show=todo&limit=200"))!;
            return $"{page.Items.Count} of {page.Total}";
        });
        yield return ("review, largest faces first, page 3", async () =>
        {
            var page = (await client.GetFromJsonAsync<RunReviewDto>($"/runs/{run}/review?order=largest&limit=200&offset=400"))!;
            return $"{page.Items.Count} of {page.Total}";
        });
        yield return ("looks like one person", async () =>
            $"{(await client.GetFromJsonAsync<List<LooksLikeDto>>($"/runs/{run}/looks-like/{person}"))!.Count} faces");
        yield return ("faces waiting, for every person", async () =>
            $"{(await client.GetFromJsonAsync<List<OpenCountDto>>($"/runs/{run}/looks-like"))!.Count} people");
        ReviewItemDto? face = null;
        yield return ("review, one face to do", async () =>
        {
            face = (await client.GetFromJsonAsync<RunReviewDto>($"/runs/{run}/review?show=todo&limit=1"))!.Items[0];
            return "1";
        });
        yield return ("who is this, one face, 10 times", async () =>
        {
            var names = 0;
            for (var i = 0; i < 10; i++) names = (await client.GetFromJsonAsync<List<WhoDto>>($"/findings/{face!.FindingId}/who?limit=200&maxDistance=2"))!.Count;
            return $"{names} names";
        });
        yield return ("a fact added and taken back, 10 times", async () =>
        {
            for (var i = 0; i < 10; i++)
            {
                var fact = await (await client.PostAsJsonAsync("/facts", new CreateFactRequest(face!.Asset.Id, "face", "yes", FromFinding: face.FindingId, By: "scale"))).Content.ReadFromJsonAsync<FactDto>();
                await client.PostAsync($"/facts/{fact!.Id}/withdraw", null);
            }
            return "20 facts";
        });
        yield return ("the facts of one photo, 10 times", async () =>
        {
            for (var i = 0; i < 10; i++) await client.GetFromJsonAsync<List<FactDto>>($"/assets/{face!.Asset.Id}/facts");
            return "";
        });
        yield return ("score", async () => $"{(await client.GetFromJsonAsync<RunScoreDto>($"/runs/{run}/score"))!.Right} right");
        yield return ("group, density", async () =>
        {
            var made = await (await client.PostAsJsonAsync($"/runs/{run}/group", new GroupRequest())).Content.ReadFromJsonAsync<GroupingDto>();
            return $"{made!.Groups} groups, {made.Grouped} faces in one";
        });
        yield return ("review with its groups, first page", async () =>
        {
            var page = (await client.GetFromJsonAsync<RunReviewDto>($"/runs/{run}/review?order=group&limit=200"))!;
            return $"{page.Items.Count} of {page.Total}";
        });
    }
}
