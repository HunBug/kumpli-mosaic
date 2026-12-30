using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Mosaic.Desktop.Services;
using Mosaic.Desktop.ViewModels;
using Mosaic.Desktop.Views;

namespace Mosaic.Desktop;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var settings = DesktopSettings.Load();
            var client = new MosaicClient(MosaicClient.CreateHttpClient(settings), settings.Server, settings.User);
            var pictures = new PictureCache(client, settings.CacheDir);
            desktop.MainWindow = new MainWindow { DataContext = new MainWindowViewModel(client, pictures) };
        }
        base.OnFrameworkInitializationCompleted();
    }
}
