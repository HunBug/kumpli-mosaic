using CommunityToolkit.Mvvm.ComponentModel;

namespace Mosaic.Desktop.ViewModels;

/// <summary>How pictures are shown, on every screen alike. Only the look: nothing of it is stored or sent anywhere.</summary>
public sealed partial class PictureLook : ObservableObject
{
    /// <summary>The tips for what every large picture can do, added to the tips of each screen that has one.</summary>
    public static IReadOnlyList<Tip> Tips { get; } =
    [
        new("Mouse wheel on the photo", "zoom in and out, at the pointer"),
        new("Right button drag", "move the zoomed photo"),
        new("Right double click", "the whole photo again"),
        new("L", "lighten: levels set right, for dark photos and faces in the shade (only on screen)"),
        new("C", "close-up: the photo zooms to the face in question by itself"),
        new("F1", "these tips off / on (more room for the photo)"),
    ];

    /// <summary>The tips at the bottom of the window are shown. On unless switched off, to give the photo more room.</summary>
    [ObservableProperty]
    public partial bool ShowTips { get; set; } = true;

    /// <summary>Dark pictures are shown with their levels set right.</summary>
    [ObservableProperty]
    public partial bool Lighten { get; set; }

    /// <summary>A large picture zooms to the box in question by itself.</summary>
    [ObservableProperty]
    public partial bool CloseUp { get; set; }
}
