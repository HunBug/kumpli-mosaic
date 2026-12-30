using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Mosaic.Desktop.ViewModels;

/// <summary>
/// "Do not show me boxes smaller than this." One setting for Compare and Verify, moved with a slider.
/// It only hides: a hidden box stays what it is (a guess, unjudged) and nothing is stored about it.
/// </summary>
public sealed partial class BoxFilter : ObservableObject
{
    /// <summary>The longer side of the smallest box still shown, in percent of the photo. 0: everything.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Label))]
    public partial double MinPercent { get; set; }

    public string Label => MinPercent <= 0 ? "all sizes"
        : string.Create(CultureInfo.InvariantCulture, $"{MinPercent:0.#} % of the photo and larger");

    /// <param name="box">x, y, width, height as parts of the photo.</param>
    public bool Shows(IReadOnlyList<double> box) => Math.Max(box[2], box[3]) >= MinPercent / 100;
}
