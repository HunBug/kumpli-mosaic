using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace Mosaic.Desktop.Controls;

/// <summary>A box to draw on a picture, as fractions of the picture, with what to write next to it.</summary>
/// <param name="Verified">True for what a person stated, false for a tool's guess. Drawn differently, everywhere.</param>
/// <param name="Side">When two runs are compared: which of them guessed this. Otherwise <see cref="BoxSide.Both"/>.</param>
public sealed record BoxMark(double X, double Y, double Width, double Height, string? Label = null, bool Verified = false, BoxSide Side = BoxSide.Both);

public enum BoxSide { Both, OnlyFirst, OnlySecond }

/// <summary>
/// A picture with boxes on it. The boxes follow the picture however it is sized: fitted whole
/// (<see cref="Fill"/> false) or filling the control with the overflow cut off (true, for grid tiles).
/// </summary>
public sealed class BoxImage : Control
{
    public static readonly StyledProperty<Bitmap?> SourceProperty = AvaloniaProperty.Register<BoxImage, Bitmap?>(nameof(Source));
    public static readonly StyledProperty<IReadOnlyList<BoxMark>?> BoxesProperty = AvaloniaProperty.Register<BoxImage, IReadOnlyList<BoxMark>?>(nameof(Boxes));
    public static readonly StyledProperty<bool> FillProperty = AvaloniaProperty.Register<BoxImage, bool>(nameof(Fill));

    // A guess is drawn dashed in amber, a verified box solid in green: the same on every screen.
    private static readonly Pen GuessPen = new(new SolidColorBrush(Color.FromRgb(0xFF, 0xC1, 0x07)), 2, new DashStyle([4, 3], 0));
    // Where two runs are compared, what only one of them guessed is still dashed, in that run's colour.
    private static readonly Pen OnlyFirstPen = new(new SolidColorBrush(Color.FromRgb(0x29, 0xB6, 0xF6)), 2, new DashStyle([4, 3], 0));
    private static readonly Pen OnlySecondPen = new(new SolidColorBrush(Color.FromRgb(0xFF, 0x4F, 0xA3)), 2, new DashStyle([4, 3], 0));
    private static readonly Pen VerifiedPen = new(new SolidColorBrush(Color.FromRgb(0x4C, 0xD9, 0x64)), 2);
    private static readonly IBrush LabelBack = new SolidColorBrush(Color.FromArgb(0xC0, 0, 0, 0));

    static BoxImage()
    {
        AffectsRender<BoxImage>(SourceProperty, BoxesProperty, FillProperty);
        AffectsMeasure<BoxImage>(SourceProperty);
        ClipToBoundsProperty.OverrideDefaultValue<BoxImage>(true);
    }

    public Bitmap? Source { get => GetValue(SourceProperty); set => SetValue(SourceProperty, value); }
    public IReadOnlyList<BoxMark>? Boxes { get => GetValue(BoxesProperty); set => SetValue(BoxesProperty, value); }
    public bool Fill { get => GetValue(FillProperty); set => SetValue(FillProperty, value); }

    protected override Size MeasureOverride(Size availableSize)
    {
        if (Source is not { } source) return default;
        if (double.IsInfinity(availableSize.Width) || double.IsInfinity(availableSize.Height)) return source.Size;
        return Fill ? availableSize : PictureFit.Rect(availableSize, source.Size, false).Size;
    }

    public override void Render(DrawingContext context)
    {
        if (Source is not { } source) return;
        var picture = PictureFit.Rect(Bounds.Size, source.Size, Fill);
        context.DrawImage(source, new Rect(source.Size), picture);

        foreach (var box in Boxes ?? [])
        {
            var rect = new Rect(picture.X + box.X * picture.Width, picture.Y + box.Y * picture.Height,
                box.Width * picture.Width, box.Height * picture.Height);
            var pen = box.Verified ? VerifiedPen
                : box.Side == BoxSide.OnlyFirst ? OnlyFirstPen : box.Side == BoxSide.OnlySecond ? OnlySecondPen : GuessPen;
            context.DrawRectangle(null, pen, rect);
            if (Fill || string.IsNullOrEmpty(box.Label)) continue;   // tiles are too small for words
            var text = new FormattedText(box.Label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                Typeface.Default, 12, Brushes.White);
            var at = new Point(rect.X, Math.Max(picture.Y, rect.Y - text.Height - 2));
            context.FillRectangle(LabelBack, new Rect(at, new Size(text.Width + 6, text.Height + 2)));
            context.DrawText(text, at + new Vector(3, 1));
        }
    }
}

/// <summary>Plain arithmetic, apart from the control so it can be used and tested without any UI.</summary>
public static class PictureFit
{
    /// <summary>Where the picture is drawn inside a control of this size.</summary>
    public static Rect Rect(Size control, Size picture, bool fill)
    {
        if (picture.Width <= 0 || picture.Height <= 0 || control.Width <= 0 || control.Height <= 0) return default;
        var scaleX = control.Width / picture.Width;
        var scaleY = control.Height / picture.Height;
        var scale = fill ? Math.Max(scaleX, scaleY) : Math.Min(scaleX, scaleY);
        var size = picture * scale;
        return new Rect((control.Width - size.Width) / 2, (control.Height - size.Height) / 2, size.Width, size.Height);
    }
}
