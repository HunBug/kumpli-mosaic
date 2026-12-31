using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Mosaic.Desktop.Services;

namespace Mosaic.Desktop.ViewModels;

public sealed partial class MainWindowViewModel : ViewModelBase
{
    private readonly MosaicClient _client;

    /// <summary>How pictures are shown on every screen: lightened, zoomed to the face in question.</summary>
    public PictureLook Look { get; } = new();

    public MainWindowViewModel(MosaicClient client, PictureCache pictures)
    {
        _client = client;
        Samples = new SamplesViewModel(client, pictures);
        Runs = new RunsViewModel(client);
        Results = new ResultsViewModel(client, pictures);
        var sizes = new BoxFilter();   // one slider for both: what is hidden in Compare is hidden in Verify
        Compare = new CompareViewModel(client, pictures, sizes);
        Verify = new VerifyViewModel(client, pictures, sizes);
        Labels = new LabelsViewModel(client, pictures);
        Places =
        [
            new("Samples", Samples), new("Runs", Runs), new("Results", Results), new("Compare", Compare), new("Verify", Verify), new("Labels", Labels), new("Guide", Guide),
        ];
        Current = Samples;
        // "Which of the two is right?" is answered in Verify, on exactly the differences Compare shows.
        Compare.JudgeRequested = (first, second, assetId) =>
        {
            Verify.OpenPair(first, second, assetId);
            OpenCommand.Execute(Places.Single(place => ReferenceEquals(place.ViewModel, Verify)));
        };
    }

    public SamplesViewModel Samples { get; }
    public RunsViewModel Runs { get; }
    public ResultsViewModel Results { get; }
    public CompareViewModel Compare { get; }
    public VerifyViewModel Verify { get; }
    public LabelsViewModel Labels { get; }
    public GuideViewModel Guide { get; } = new();

    /// <summary>The places of the lab. Only the ones that exist can be opened.</summary>
    public IReadOnlyList<PlaceItem> Places { get; }

    [ObservableProperty]
    public partial ViewModelBase Current { get; set; }

    [ObservableProperty]
    public partial string ServerStatus { get; set; } = "Connecting…";

    [ObservableProperty]
    public partial bool IsConnected { get; set; }

    [RelayCommand]
    private void Open(PlaceItem place)
    {
        if (place.ViewModel is null || ReferenceEquals(place.ViewModel, Current)) return;
        (Current as IPlace)?.Leave();
        Current = place.ViewModel;
        (Current as IPlace)?.Enter();
    }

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

public sealed record PlaceItem(string Name, ViewModelBase? ViewModel)
{
    public bool Exists => ViewModel is not null;
    public string Label => Exists ? Name : Name + " (later)";
}
