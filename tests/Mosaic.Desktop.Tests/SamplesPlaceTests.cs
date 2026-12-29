using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Mosaic.Desktop.Services;
using Mosaic.Desktop.ViewModels;
using Mosaic.Desktop.Views;
using Mosaic.TestKit;

namespace Mosaic.Desktop.Tests;

public class SamplesPlaceTests(PostgresFixture postgres)
{
    private static async Task UntilAsync(Func<bool> condition, string what)
    {
        for (var i = 0; i < 200 && !condition(); i++)
        {
            await Task.Delay(25);
            Dispatcher.UIThread.RunJobs();
        }
        Assert.True(condition(), "Waited 5 seconds for: " + what);
    }

    private static string Screenshot(Window window, string name)
    {
        Dispatcher.UIThread.RunJobs();
        var folder = Path.Combine(Fixtures.RepoRoot(), "data", "screenshots");
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, name + ".png");
#pragma warning disable CS0618 // The plain overload is enough for a test picture.
        window.CaptureRenderedFrame()!.Save(file);
#pragma warning restore CS0618
        return file;
    }

    [AvaloniaFact]
    public async Task Scan_make_a_sample_see_the_grid_open_a_picture()
    {
        await using var app = await MosaicApp.StartAsync(postgres);
        var client = new MosaicClient(app.CreateClient(), "the test server");
        var viewModel = new MainWindowViewModel(client, new PictureCache(client, Fixtures.NewTempFolder("desktop-cache")));
        var window = new MainWindow { DataContext = viewModel };
        window.Show();

        await UntilAsync(() => viewModel.IsConnected, "the connection");
        Assert.Contains("Connected to the test server", viewModel.ServerStatus);
        var samples = viewModel.Samples;
        await UntilAsync(() => samples.Roots.Count > 0, "the list of roots");
        Assert.Equal(["fixtures"], samples.Roots);

        // Nothing is scanned yet: making a sample says so instead of showing an empty grid.
        await samples.CreateSampleCommand.ExecuteAsync(null);
        Assert.Equal("Nothing matches. Was this folder scanned?", samples.Error);

        await samples.ScanCommand.ExecuteAsync(null);
        Assert.StartsWith("Scan done: 14 files, 14 new", samples.ScanStatus);

        await samples.CreateSampleCommand.ExecuteAsync(null);
        Assert.Null(samples.Error);
        await UntilAsync(() => samples.Rows.Count > 0, "the grid");
        var tiles = samples.Rows.SelectMany(row => row.Tiles).ToList();
        Assert.Equal(9, tiles.Count);   // photos only, each once
        Assert.Contains("9 files", samples.GridTitle);

        // Every tile shows its picture, except the broken one, which says why.
        await UntilAsync(() => tiles.All(tile => tile.Thumb.IsCompleted), "the thumbnails");
        var broken = Assert.Single(tiles, tile => tile.Thumb.Result is null);
        Assert.Equal("broken.jpg", broken.Asset.FileName);
        Assert.Equal("The picture cannot be decoded.", broken.Problem);
        Screenshot(window, "samples-grid");

        // Open one, step with the keys, close with Esc.
        var first = tiles[0];
        first.OpenCommand.Execute(null);
        Assert.True(samples.IsViewing);
        await UntilAsync(() => samples.ViewedPicture!.IsCompleted, "the large picture");
        Screenshot(window, "samples-viewer");
        window.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None);
        Assert.Same(tiles[1], samples.Viewed);
        window.KeyPressQwerty(PhysicalKey.ArrowLeft, RawInputModifiers.None);
        window.KeyPressQwerty(PhysicalKey.ArrowLeft, RawInputModifiers.None);   // at the first one: stays
        Assert.Same(first, samples.Viewed);
        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Assert.False(samples.IsViewing);

        window.Close();
    }

    [AvaloniaFact]
    public async Task The_grid_draws_only_the_rows_in_view()
    {
        await using var app = await MosaicApp.StartAsync(postgres);
        await app.ScanAsync();
        var client = new MosaicClient(app.CreateClient(), "the test server");
        var viewModel = new MainWindowViewModel(client, new PictureCache(client, Fixtures.NewTempFolder("desktop-cache")));
        var window = new MainWindow { DataContext = viewModel, Width = 700, Height = 420 };
        window.Show();
        await UntilAsync(() => viewModel.Samples.Roots.Count > 0, "the connection and the list of roots");

        viewModel.Samples.PhotosOnly = false;
        await viewModel.Samples.CreateSampleCommand.ExecuteAsync(null);
        await UntilAsync(() => viewModel.Samples.Rows.Count > 0, "the grid");
        Dispatcher.UIThread.RunJobs();

        // 13 files in a narrow window make several rows; only those that fit are built, and only their pictures fetched.
        var rows = viewModel.Samples.Rows;
        Assert.True(rows.Count >= 5, $"expected at least 5 rows, got {rows.Count}");
        var drawn = window.GetVisualDescendants().OfType<Button>().Count(button => button.DataContext is AssetTileViewModel);
        Assert.InRange(drawn, 1, rows.Sum(row => row.Tiles.Count) - 1);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_server_that_is_not_there_is_said_plainly()
    {
        var settings = new DesktopSettings("http://127.0.0.1:9", null, Fixtures.NewTempFolder("desktop-cache"));
        var client = new MosaicClient(MosaicClient.CreateHttpClient(settings), settings.Server);
        var viewModel = new MainWindowViewModel(client, new PictureCache(client, settings.CacheDir));

        await viewModel.ConnectAsync();

        Assert.False(viewModel.IsConnected);
        Assert.StartsWith("The server at http://127.0.0.1:9 cannot be reached", viewModel.ServerStatus);
    }
}
