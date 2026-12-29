using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Mosaic.TestKit;

namespace Mosaic.Worker.Tests;

public class ToolProcessTests
{
    private static readonly ToolDefinition Standin = ToolDefinition
        .LoadAll(Path.Combine(Fixtures.RepoRoot(), "tools"), problem => Assert.Fail(problem))
        .Single(tool => tool.Name == "standin");

    private static readonly string Picture = Path.Combine(Fixtures.Archive, "faces", "mona-lisa.jpg");

    private static JsonElement Settings(object value) => JsonSerializer.SerializeToElement(value);

    [Fact]
    public async Task A_tool_answers_each_file_and_stays_loaded_between_them()
    {
        await using var tool = await ToolProcess.StartAsync(Standin, NullLogger.Instance, CancellationToken.None);

        var one = await tool.RunAsync("a", Picture, "photo", Settings(new { boxes = 2 }), "/tmp", CancellationToken.None);
        var two = await tool.RunAsync("b", Picture, "photo", Settings(new { }), "/tmp", CancellationToken.None);

        Assert.Equal(2, one.Count);
        Assert.Single(two);
        Assert.All(one, finding =>
        {
            Assert.Equal("box", finding.Kind);
            Assert.Equal(4, finding.Region!.Box!.Count);
            Assert.InRange(finding.Score!.Value, 0, 1);
        });
        Assert.False(tool.HasExited);
    }

    [Fact]
    public async Task A_file_the_tool_cannot_do_is_an_answer_not_a_crash()
    {
        await using var tool = await ToolProcess.StartAsync(Standin, NullLogger.Instance, CancellationToken.None);

        var refused = await Assert.ThrowsAsync<ToolItemException>(() =>
            tool.RunAsync("a", Picture, "photo", Settings(new { failOn = "mona" }), "/tmp", CancellationToken.None));
        Assert.Equal("asked to fail on this file", refused.Message);
        var missing = await Assert.ThrowsAsync<ToolItemException>(() =>
            tool.RunAsync("b", "/no/such/file.jpg", "photo", Settings(new { }), "/tmp", CancellationToken.None));
        Assert.Contains("No such file", missing.Message);

        // The tool is still there for the next file.
        Assert.Single(await tool.RunAsync("c", Picture, "photo", Settings(new { }), "/tmp", CancellationToken.None));
    }

    [Fact]
    public async Task A_tool_that_dies_is_reported_as_broken()
    {
        await using var tool = await ToolProcess.StartAsync(Standin, NullLogger.Instance, CancellationToken.None);

        var broken = await Assert.ThrowsAsync<ToolBrokenException>(() =>
            tool.RunAsync("a", Picture, "photo", Settings(new { crashOn = "mona" }), "/tmp", CancellationToken.None));

        Assert.Contains("stopped while this item (exit code 3)", broken.Message);
        Assert.True(tool.HasExited);
    }

    [Fact]
    public async Task A_tool_that_hangs_is_given_up_on()
    {
        var impatient = Standin with { ItemTimeoutSeconds = 1 };
        await using var tool = await ToolProcess.StartAsync(impatient, NullLogger.Instance, CancellationToken.None);

        var broken = await Assert.ThrowsAsync<ToolBrokenException>(() =>
            tool.RunAsync("a", Picture, "photo", Settings(new { sleepMs = 5000 }), "/tmp", CancellationToken.None));

        Assert.Contains("took longer than 1 seconds", broken.Message);
    }

    [Fact]
    public async Task A_tool_that_cannot_start_or_never_gets_ready_says_so()
    {
        var noSuchProgram = Standin with { Command = ["no-such-program-anywhere"] };
        await Assert.ThrowsAsync<ToolBrokenException>(() => ToolProcess.StartAsync(noSuchProgram, NullLogger.Instance, CancellationToken.None));

        var silent = Standin with { Command = ["python3", "-c", "import time; time.sleep(30)"], StartTimeoutSeconds = 1 };
        var broken = await Assert.ThrowsAsync<ToolBrokenException>(() => ToolProcess.StartAsync(silent, NullLogger.Instance, CancellationToken.None));
        Assert.Contains("getting ready", broken.Message);

        var chatty = Standin with { Command = ["python3", "-c", "print('hello, I am not JSON')"] };
        broken = await Assert.ThrowsAsync<ToolBrokenException>(() => ToolProcess.StartAsync(chatty, NullLogger.Instance, CancellationToken.None));
        Assert.Contains("not an answer", broken.Message);
    }

    [Fact]
    public void A_tool_folder_without_the_needed_fields_is_skipped_with_a_reason()
    {
        var folder = Fixtures.NewTempFolder("tools");
        Directory.CreateDirectory(Path.Combine(folder, "good"));
        File.WriteAllText(Path.Combine(folder, "good", "tool.json"), """{"name":"g","version":"1","reads":["photo"],"finds":["x"],"command":["true"]}""");
        Directory.CreateDirectory(Path.Combine(folder, "half"));
        File.WriteAllText(Path.Combine(folder, "half", "tool.json"), """{"name":"h"}""");
        Directory.CreateDirectory(Path.Combine(folder, "garbled"));
        File.WriteAllText(Path.Combine(folder, "garbled", "tool.json"), "{ not json");
        Directory.CreateDirectory(Path.Combine(folder, "not-a-tool"));

        var problems = new List<string>();
        var tools = ToolDefinition.LoadAll(folder, problems.Add);

        Assert.Equal("g", Assert.Single(tools).Name);
        Assert.Equal(2, problems.Count);
    }
}
