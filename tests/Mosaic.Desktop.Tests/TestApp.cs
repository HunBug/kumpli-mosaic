using Avalonia;
using Avalonia.Headless;
using Mosaic.Desktop.Tests;
using Mosaic.TestKit;

[assembly: AvaloniaTestApplication(typeof(TestApp))]
[assembly: AssemblyFixture(typeof(PostgresFixture))]

namespace Mosaic.Desktop.Tests;

/// <summary>The real app, drawn for real (Skia) but into memory instead of a screen.</summary>
public static class TestApp
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UseSkia()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}
