using CommunityToolkit.Mvvm.ComponentModel;

namespace Mosaic.Desktop.ViewModels;

/// <summary>One line of the tips at the bottom of the window: the keys or the mouse move, and what it does.</summary>
public sealed record Tip(string Keys, string What);

public class ViewModelBase : ObservableObject
{
    /// <summary>
    /// What can be done on this screen, shown at the bottom of the window. A rule of the app: every key
    /// and every mouse move that is not a plain button is listed here, so nothing has to be remembered.
    /// </summary>
    public virtual IReadOnlyList<Tip> Tips => [];
}

/// <summary>One of the places of the lab. Told when it is opened and when it is left, so it only asks the server while shown.</summary>
public interface IPlace
{
    void Enter();
    void Leave();
}
