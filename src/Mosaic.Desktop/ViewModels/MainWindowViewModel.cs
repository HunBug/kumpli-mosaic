using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Mosaic.Desktop.Services;

namespace Mosaic.Desktop.ViewModels;

public sealed partial class MainWindowViewModel : ViewModelBase
{
    private readonly MosaicClient _client;

    public MainWindowViewModel(MosaicClient client, PictureCache pictures)
    {
        _client = client;
        Samples = new SamplesViewModel(client, pictures);
    }

    public SamplesViewModel Samples { get; }

    /// <summary>The places of the lab. Only the ones that exist can be opened.</summary>
    public IReadOnlyList<PlaceItem> Places { get; } =
    [
        new("Samples", true), new("Runs", false), new("Results", false), new("Verify", false), new("Compare", false),
    ];

    [ObservableProperty]
    public partial string ServerStatus { get; set; } = "Connecting…";

    [ObservableProperty]
    public partial bool IsConnected { get; set; }

    [RelayCommand]
    public async Task ConnectAsync()
    {
        ServerStatus = $"Connecting to {_client.ServerName}…";
        try
        {
            var health = await _client.HealthAsync();
            IsConnected = health.Database;
            ServerStatus = health.Database
                ? $"Connected to {_client.ServerName} (server {health.Version})"
                : $"The server at {_client.ServerName} answers, but its database does not.";
        }
        catch (MosaicApiException e)
        {
            IsConnected = false;
            ServerStatus = e.Message;
        }
        if (IsConnected) await Samples.LoadAsync();
    }
}

public sealed record PlaceItem(string Name, bool Exists)
{
    public string Label => Exists ? Name : Name + " (later)";
}
