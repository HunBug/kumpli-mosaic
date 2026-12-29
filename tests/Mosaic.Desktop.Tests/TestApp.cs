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
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
        .AfterSetup(_ => ShapeSomeTextFirst());

    /// <summary>
    /// Only tests hold the server and the desktop app in one process. The server's libvips brings the system's
    /// HarfBuzz with it; Avalonia has its own. If libvips loads first, Avalonia's text shaping ends up calling
    /// into the system's copy and the process dies (a segmentation fault in hb_shape_plan_create_cached2).
    /// Shaping one text before any test starts a server binds Avalonia's calls to its own copy.
    /// </summary>
    private static void ShapeSomeTextFirst()
    {
        var layout = new Avalonia.Media.TextFormatting.TextLayout("Mosaic", Avalonia.Media.Typeface.Default, 12, Avalonia.Media.Brushes.Black);
        _ = layout.Width;
    }
}
