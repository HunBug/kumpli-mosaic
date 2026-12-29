namespace Mosaic.Worker.Tests;

public class PlaceholderTests
{
    [Fact]
    public void The_worker_project_builds() => Assert.NotNull(typeof(Program).Assembly);
}
