using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dapper;
using Microsoft.Extensions.Logging.Abstractions;
using Mosaic.Contracts;
using Mosaic.TestKit;
using Npgsql;

[assembly: AssemblyFixture(typeof(PostgresFixture))]

namespace Mosaic.Worker.Tests;

/// <summary>The whole path: a run is made, a real worker with the stand-in tool does it, findings are stored.</summary>
public class RunTests(PostgresFixture postgres)
{
    // Only the stand-in: tests never start a real model.
    private static readonly IReadOnlyList<ToolDefinition> Tools =
        [.. ToolDefinition.LoadAll(Path.Combine(Fixtures.RepoRoot(), "tools"), problem => Assert.Fail(problem)).Where(tool => tool.Name == "standin")];

    private sealed record World(MosaicApp App, HttpClient Client, SampleDto Sample) : IAsyncDisposable
    {
        public RunnerLoop Runner(string name, int batch = 2, IReadOnlyList<ToolDefinition>? tools = null, IGpuProbe? gpu = null) => new(
            new ServerClient(App.CreateClient()), tools ?? Tools,
            new WorkerOptions { Name = name, WorkDir = Fixtures.NewTempFolder("work-" + name), Batch = batch, IdleSeconds = 0.05 },
            NullLogger<RunnerLoop>.Instance, gpu ?? new FixedGpu(null));

        public async Task<RunDto> StartRunAsync(object? settings = null)
        {
            var response = await Client.PostAsJsonAsync("/runs", new CreateRunRequest("standin", Sample.Id,
                Settings: settings is null ? null : JsonSerializer.SerializeToElement(settings)));
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            return (await response.Content.ReadFromJsonAsync<RunDto>())!;
        }

        public async Task<RunDto> RunAsync(long id) => (await Client.GetFromJsonAsync<RunDto>($"/runs/{id}"))!;

        public async Task<List<T>> QueryAsync<T>(string sql)
        {
            await using var conn = new NpgsqlConnection(App.ConnectionString);
            return [.. await conn.QueryAsync<T>(sql)];
        }

        public ValueTask DisposeAsync() => App.DisposeAsync();
    }

    private sealed class FixedGpu(int? freeMb) : IGpuProbe
    {
        public int? Free { get; set; } = freeMb;
        public int? FreeMemoryMb() => Free;
    }

    [Fact]
    public async Task Embeddings_are_stored_with_their_model_and_can_be_searched()
    {
        await using var world = await StartAsync();
        var run = await world.StartRunAsync(new { embed = true, boxes = 2 });

        run = await WorkUntilDoneAsync(world, run.Id, world.Runner("the-desk"));

        Assert.Equal(16, run.Findings);
        var findings = (await world.Client.GetFromJsonAsync<List<StoredFindingDto>>($"/runs/{run.Id}/findings"))!;
        Assert.All(findings, finding => Assert.Equal("standin-4", finding.EmbeddingModel));
        Assert.Equal([(16, 4)], await world.QueryAsync<(int, int)>("select count(*)::int, max(dims) from finding_embedding where model = 'standin-4'"));

        // The nearest neighbour of a finding's own vector is itself: the vectors went in as they came.
        var some = findings[3];
        var nearest = await world.QueryAsync<long>($"""
            select e.finding_id from finding_embedding e
             order by e.embedding <=> (select embedding from finding_embedding where finding_id = {some.Id}) limit 1
            """);
        Assert.Equal([some.Id], nearest);

        // They go with the run.
        await world.Client.DeleteAsync($"/runs/{run.Id}");
        Assert.Equal([0], await world.QueryAsync<int>("select count(*)::int from finding_embedding"));
    }

    [Fact]
    public async Task A_tool_that_needs_gpu_memory_waits_until_enough_is_free()
    {
        await using var world = await StartAsync();
        var run = await world.StartRunAsync();
        var hungry = Tools.Select(tool => tool with { GpuMemoryMb = 1500 }).ToList();
        var gpu = new FixedGpu(400);   // another program holds the GPU
        await using var runner = world.Runner("the-desk", tools: hungry, gpu: gpu);

        Assert.Equal(0, await runner.RunOnceAsync(CancellationToken.None));
        Assert.Equal((9, 0), ((await world.RunAsync(run.Id)).Waiting, (await world.RunAsync(run.Id)).Working));   // nothing taken, no try used up

        gpu.Free = 4000;
        Assert.Equal(2, await runner.RunOnceAsync(CancellationToken.None));

        // Once loaded, the tool's own use of the memory must not stop it.
        gpu.Free = 100;
        Assert.Equal(2, await runner.RunOnceAsync(CancellationToken.None));

        // A machine without a GPU runs such tools on the CPU.
        await using var laptop = world.Runner("the-desk", tools: hungry, gpu: new FixedGpu(null));
        Assert.Equal(2, await laptop.RunOnceAsync(CancellationToken.None));
    }

    private async Task<World> StartAsync(int leaseSeconds = 600)
    {
        var app = await MosaicApp.StartAsync(postgres, settings: new Dictionary<string, string> { ["Mosaic:LeaseSeconds"] = leaseSeconds.ToString() });
        await app.ScanAsync();
        var client = app.CreateClient();
        // A runner must have offered the tool before a run of it can be made.
        await client.PostAsJsonAsync("/runners/hello", new RunnerHelloRequest("the-desk", [.. Tools.Select(t => t.Info)]));
        var sample = await (await client.PostAsJsonAsync("/samples", new CreateSampleRequest("everything", "fixtures"))).Content.ReadFromJsonAsync<SampleDto>();
        return new World(app, client, sample!);
    }

    /// <summary>Lets runners work until the run has no open items, or fails the test after 30 seconds.</summary>
    private static async Task<RunDto> WorkUntilDoneAsync(World world, long runId, params RunnerLoop[] runners)
    {
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var loops = runners.Select(runner => runner.RunAsync(stop.Token)).ToArray();
        try
        {
            while (true)
            {
                var run = await world.RunAsync(runId);
                if (run.State is RunState.Done or RunState.DoneWithFailures) return run;
                Assert.False(stop.IsCancellationRequested, $"The run did not finish in 30 seconds: {run}");
                await Task.Delay(50);
            }
        }
        finally
        {
            stop.Cancel();
            await Task.WhenAll(loops);
            foreach (var runner in runners) await runner.DisposeAsync();
        }
    }

    [Fact]
    public async Task A_run_goes_from_started_to_findings_stored()
    {
        await using var world = await StartAsync();
        var run = await world.StartRunAsync(new { boxes = 2 });
        // 9 photos: the tool reads photos only, so the video, sound and text of the sample are not items.
        Assert.Equal((9, 9, RunState.Running), (run.Total, run.Waiting, run.State));

        run = await WorkUntilDoneAsync(world, run.Id, world.Runner("the-desk"));

        // The broken picture cannot be fetched as a picture: failed with the reason, after three tries. The rest is done.
        Assert.Equal((8, 1, RunState.DoneWithFailures), (run.Done, run.Failed, run.State));
        Assert.Equal(16, run.Findings);
        var failed = Assert.Single((await world.Client.GetFromJsonAsync<List<RunItemDto>>($"/runs/{run.Id}/items?state=failed"))!);
        Assert.Equal((3, "The picture cannot be decoded."), (failed.Attempts, failed.Error));

        var findings = (await world.Client.GetFromJsonAsync<List<StoredFindingDto>>($"/runs/{run.Id}/findings"))!;
        Assert.All(findings, finding =>
        {
            Assert.Equal("box", finding.Kind);
            Assert.Null(new Mosaic.Core.Box(finding.Region!.Box![0], finding.Region.Box[1], finding.Region.Box[2], finding.Region.Box[3]).Problem());
        });
        var oneAsset = findings[0].AssetId;
        Assert.Equal(2, (await world.Client.GetFromJsonAsync<List<StoredFindingDto>>($"/runs/{run.Id}/findings?assetId={oneAsset}"))!.Count);
    }

    [Fact]
    public async Task Two_runners_share_a_run_and_never_do_the_same_item()
    {
        await using var world = await StartAsync();
        var run = await world.StartRunAsync(new { sleepMs = 30 });
        var one = world.Runner("one", batch: 1);
        var two = world.Runner("two", batch: 1);
        await world.Client.PostAsJsonAsync("/runners/hello", new RunnerHelloRequest("one", [.. Tools.Select(t => t.Info)]));
        await world.Client.PostAsJsonAsync("/runners/hello", new RunnerHelloRequest("two", [.. Tools.Select(t => t.Info)]));

        run = await WorkUntilDoneAsync(world, run.Id, one, two);

        Assert.Equal(8, run.Done);
        // Each good item was handed out exactly once, and both runners took part.
        Assert.Equal([1], await world.QueryAsync<int>($"select distinct attempts from run_item where run_id = {run.Id} and state = 'done'"));
        Assert.Equal(8, one.ItemsDone + two.ItemsDone);
        Assert.True(one.ItemsDone > 0 && two.ItemsDone > 0, $"one did {one.ItemsDone}, two did {two.ItemsDone}");
        Assert.Equal(8, run.Findings);
    }

    [Fact]
    public async Task Items_of_a_runner_that_vanished_come_back_and_are_finished_by_another()
    {
        await using var world = await StartAsync(leaseSeconds: 1);
        var run = await world.StartRunAsync();

        // A runner takes three items and is never heard of again.
        await world.Client.PostAsJsonAsync("/runners/hello", new RunnerHelloRequest("ghost", [.. Tools.Select(t => t.Info)]));
        var taken = await (await world.Client.PostAsJsonAsync("/work/lease", new LeaseRequest("ghost", 3))).Content.ReadFromJsonAsync<List<WorkItem>>();
        Assert.Equal(3, taken!.Count);
        Assert.Equal(3, (await world.RunAsync(run.Id)).Working);

        run = await WorkUntilDoneAsync(world, run.Id, world.Runner("the-desk"));

        Assert.Equal(8, run.Done);
        Assert.Equal(8, run.Findings);

        // What the ghost sends after its time is up is refused, and changes nothing.
        var late = await world.Client.PostAsJsonAsync("/work/result",
            new WorkResult("ghost", run.Id, taken[0].AssetId, true, [new FindingDto("box"), new FindingDto("box")]));
        Assert.Equal(HttpStatusCode.Conflict, late.StatusCode);
        Assert.Equal(8, (await world.RunAsync(run.Id)).Findings);
    }

    [Fact]
    public async Task A_tool_that_crashes_on_one_file_fails_that_file_only()
    {
        await using var world = await StartAsync();
        var sha = (await world.QueryAsync<string>("select a.sha256 from asset a join asset_path p on p.asset_id = a.id where p.rel_path = 'faces/night-watch.jpg'")).Single();
        var run = await world.StartRunAsync(new { crashOn = sha[..16] });
        var runner = world.Runner("the-desk");

        run = await WorkUntilDoneAsync(world, run.Id, runner);

        Assert.Equal((7, 2), (run.Done, run.Failed));   // the crash file and the broken picture
        var items = (await world.Client.GetFromJsonAsync<List<RunItemDto>>($"/runs/{run.Id}/items?state=failed"))!;
        var crashed = Assert.Single(items, item => item.Error!.Contains("exit code 3"));
        Assert.Equal(3, crashed.Attempts);
        Assert.Equal(7, run.Findings);

        // "Try the failed ones again" puts them back; with the cause still there they fail again.
        var again = await world.Client.PostAsync($"/runs/{run.Id}/retry-failed", null);
        Assert.Equal(2, (await again.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("again").GetInt32());
        Assert.Equal(RunState.Running, (await world.RunAsync(run.Id)).State);
    }

    [Fact]
    public async Task What_a_tool_returns_wrongly_is_refused_and_not_stored()
    {
        await using var world = await StartAsync();
        var run = await world.StartRunAsync(new { badBox = true });

        run = await WorkUntilDoneAsync(world, run.Id, world.Runner("the-desk"));

        Assert.Equal((0, 9, 0), (run.Done, run.Failed, run.Findings));
        var items = (await world.Client.GetFromJsonAsync<List<RunItemDto>>($"/runs/{run.Id}/items"))!;
        Assert.Equal(8, items.Count(item => item.Error!.StartsWith("The tool returned a bad region.") && item.Attempts == 1));
    }

    [Fact]
    public async Task A_run_can_be_stopped_resumed_and_deleted_at_any_moment()
    {
        await using var world = await StartAsync();
        var run = await world.StartRunAsync(new { sleepMs = 150 });
        var runner = world.Runner("the-desk", batch: 1);
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var loop = runner.RunAsync(stop.Token);

        async Task<RunDto> WaitAsync(Func<RunDto, bool> until)
        {
            while (true)
            {
                var now = await world.RunAsync(run.Id);
                if (until(now)) return now;
                Assert.False(stop.IsCancellationRequested, "waited too long: " + now);
                await Task.Delay(20);
            }
        }

        await WaitAsync(r => r.Done >= 2);
        await world.Client.PostAsync($"/runs/{run.Id}/stop", null);
        // The item in hand is finished; nothing new is taken.
        var stopped = await WaitAsync(r => r.Working == 0);
        Assert.Equal(RunState.Stopped, stopped.State);
        await Task.Delay(500);
        Assert.Equal(stopped.Done + stopped.Failed, (await world.RunAsync(run.Id)).Done + (await world.RunAsync(run.Id)).Failed);
        Assert.True(stopped.Waiting > 0);

        await world.Client.PostAsync($"/runs/{run.Id}/resume", null);
        await WaitAsync(r => r.Done > stopped.Done);

        // Deleted in the middle of an item: the findings go with the run, the worker carries on.
        Assert.Equal(HttpStatusCode.NoContent, (await world.Client.DeleteAsync($"/runs/{run.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await world.Client.GetAsync($"/runs/{run.Id}")).StatusCode);
        Assert.Equal([0], await world.QueryAsync<int>("select count(*)::int from finding"));
        Assert.Equal([0], await world.QueryAsync<int>("select count(*)::int from run_item"));

        var second = await world.StartRunAsync();
        while ((await (await world.Client.GetAsync($"/runs/{second.Id}")).Content.ReadFromJsonAsync<RunDto>())!.State == RunState.Running)
        {
            Assert.False(stop.IsCancellationRequested, "the second run did not finish");
            await Task.Delay(50);
        }
        stop.Cancel();
        await loop;
        await runner.DisposeAsync();

        // The archive and the sample are as they were; the sample cannot be deleted while a run uses it.
        Assert.Equal(HttpStatusCode.Conflict, (await world.Client.DeleteAsync($"/samples/{world.Sample.Id}")).StatusCode);
    }

    [Fact]
    public async Task A_paused_runner_gets_nothing_and_an_unknown_one_is_told_to_say_hello()
    {
        await using var world = await StartAsync();
        await world.StartRunAsync();

        Assert.Equal(HttpStatusCode.NotFound, (await world.Client.PostAsJsonAsync("/work/lease", new LeaseRequest("stranger", 1))).StatusCode);

        var desk = (await world.Client.GetFromJsonAsync<List<RunnerDto>>("/runners"))!.Single();
        Assert.Equal((RunnerTrust.Home, "standin"), (desk.Trust, desk.Tools.Single().Name));
        await world.Client.PostAsync($"/runners/{desk.Id}/pause", null);
        Assert.Empty((await (await world.Client.PostAsJsonAsync("/work/lease", new LeaseRequest("the-desk", 5))).Content.ReadFromJsonAsync<List<WorkItem>>())!);
        await world.Client.PostAsync($"/runners/{desk.Id}/resume", null);
        Assert.Equal(5, (await (await world.Client.PostAsJsonAsync("/work/lease", new LeaseRequest("the-desk", 5))).Content.ReadFromJsonAsync<List<WorkItem>>())!.Count);
        Assert.Equal(5, (await world.Client.GetFromJsonAsync<List<RunnerDto>>("/runners"))!.Single().ItemsInHand);
    }

    [Fact]
    public async Task A_run_needs_a_known_tool_a_sample_and_something_to_read()
    {
        await using var world = await StartAsync();

        async Task<HttpStatusCode> PostAsync(CreateRunRequest request) => (await world.Client.PostAsJsonAsync("/runs", request)).StatusCode;

        Assert.Equal(HttpStatusCode.BadRequest, await PostAsync(new CreateRunRequest("no-such-tool", world.Sample.Id)));
        Assert.Equal(HttpStatusCode.BadRequest, await PostAsync(new CreateRunRequest("standin", world.Sample.Id, ToolVersion: "99")));
        Assert.Equal(HttpStatusCode.BadRequest, await PostAsync(new CreateRunRequest("standin", 424242)));
        Assert.Equal(HttpStatusCode.BadRequest, await PostAsync(new CreateRunRequest("standin", world.Sample.Id, Settings: JsonSerializer.SerializeToElement(new[] { 1 }))));

        var texts = await (await world.Client.PostAsJsonAsync("/samples", new CreateSampleRequest("texts", "fixtures", "notes"))).Content.ReadFromJsonAsync<SampleDto>();
        Assert.Equal(HttpStatusCode.BadRequest, await PostAsync(new CreateRunRequest("standin", texts!.Id)));
        Assert.Empty((await world.Client.GetFromJsonAsync<List<RunDto>>("/runs"))!);
    }
}
