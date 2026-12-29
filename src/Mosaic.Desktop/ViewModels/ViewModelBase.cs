using CommunityToolkit.Mvvm.ComponentModel;

namespace Mosaic.Desktop.ViewModels;

public class ViewModelBase : ObservableObject
{
}

/// <summary>One of the places of the lab. Told when it is opened and when it is left, so it only asks the server while shown.</summary>
public interface IPlace
{
    void Enter();
    void Leave();
}
