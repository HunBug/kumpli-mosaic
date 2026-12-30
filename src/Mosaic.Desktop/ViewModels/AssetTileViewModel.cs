using System.Globalization;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Mosaic.Contracts;
using Mosaic.Desktop.Controls;
using Mosaic.Desktop.Services;

namespace Mosaic.Desktop.ViewModels;

/// <summary>One picture in a grid. Its thumbnail is fetched only when the grid first shows it.</summary>
public sealed partial class AssetTileViewModel(AssetDto asset, PictureCache pictures, Action<AssetTileViewModel> open) : ObservableObject
{
    private Task<Bitmap?>? _thumb;

    public AssetDto Asset { get; } = asset;

    public Task<Bitmap?> Thumb => _thumb ??= pictures.GetAsync(Asset, ImageSize.Thumb, problem => Problem = problem);

    /// <summary>Why there is no picture, when there is none.</summary>
    [ObservableProperty]
    public partial string? Problem { get; set; }

    /// <summary>What a run found in this picture. Empty in places that show no run.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Badge))]
    public partial IReadOnlyList<BoxMark> Boxes { get; set; } = [];

    /// <summary>The labels a run gave this picture or something in it ("female breast, exposed", "level: nude"). Empty when the tool gives none.</summary>
    public IReadOnlyList<string> Labels { get; set; } = [];

    /// <summary>What a run said of the picture as a whole, in words. Null when nothing.</summary>
    public string? Whole { get; set; }

    /// <summary>What the corner of the tile says instead of the number of boxes, in places that have more to say.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Badge))]
    public partial string? BadgeText { get; set; }

    /// <summary>False in places where the number of boxes says nothing (Compare): then only <see cref="BadgeText"/> is shown.</summary>
    public bool CountInBadge { get; init; } = true;

    public string? Badge => BadgeText ?? (Boxes.Count == 0 || !CountInBadge ? null : Boxes.Count.ToString(CultureInfo.InvariantCulture));

    public string Caption => Asset.BestDate is { } date
        ? date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
        : "no date";

    public string Tooltip => $"{Asset.FileName}\n{Caption} (from {Asset.BestDateSource ?? "nothing"})";

    [RelayCommand]
    private void Open() => open(this);
}

/// <summary>One line of the grid. The grid shows only the lines in view.</summary>
public sealed record TileRow(IReadOnlyList<AssetTileViewModel> Tiles);
