using System.Globalization;
using Avalonia;
using System.Windows.Input;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace Mosaic.Desktop.Controls;

/// <summary>A box to draw on a picture, as fractions of the picture, with what to write next to it.</summary>
/// <param name="Verified">True for what a person stated, false for a tool's guess. Drawn differently, everywhere.</param>
/// <param name="Rejected">With <paramref name="Verified"/>: a person said there is no such thing here.</param>
/// <param name="Current">The one being judged right now: drawn thicker.</param>
/// <param name="Side">When two runs are compared: which of them guessed this. Otherwise <see cref="BoxSide.Both"/>.</param>
public sealed record BoxMark(double X, double Y, double Width, double Height, string? Label = null, bool Verified = false, BoxSide Side = BoxSide.Both, bool Rejected = false, bool Current = false);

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
    // Verified is always solid: green for "yes, one is here", red for "no, none is here".
    private static readonly Pen RejectedPen = new(new SolidColorBrush(Color.FromRgb(0xE0, 0x50, 0x50)), 2);
    private static readonly Pen DraftPen = new(Brushes.White, 1.5, new DashStyle([2, 2], 0));
    private static readonly IBrush LabelBack = new SolidColorBrush(Color.FromArgb(0xC0, 0, 0, 0));

    /// <summary>When set, a box can be drawn on the picture with the mouse; the command gets it as a <see cref="BoxMark"/>.</summary>
    public static readonly StyledProperty<ICommand?> DrawnCommandProperty = AvaloniaProperty.Register<BoxImage, ICommand?>(nameof(DrawnCommand));

    public ICommand? DrawnCommand { get => GetValue(DrawnCommandProperty); set => SetValue(DrawnCommandProperty, value); }

    private Point? _dragFrom;
    private Point _dragTo;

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
            var pen = box.Verified ? (box.Rejected ? RejectedPen : VerifiedPen)
                : box.Side == BoxSide.OnlyFirst ? OnlyFirstPen : box.Side == BoxSide.OnlySecond ? OnlySecondPen : GuessPen;
            if (box.Current) pen = new Pen(pen.Brush, 4, pen.DashStyle);
            context.DrawRectangle(null, pen, rect);
            if (Fill || string.IsNullOrEmpty(box.Label)) continue;   // tiles are too small for words
            var text = new FormattedText(box.Label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                Typeface.Default, 12, Brushes.White);
            var at = new Point(rect.X, Math.Max(picture.Y, rect.Y - text.Height - 2));
            context.FillRectangle(LabelBack, new Rect(at, new Size(text.Width + 6, text.Height + 2)));
            context.DrawText(text, at + new Vector(3, 1));
        }
        if (_dragFrom is { } from) context.DrawRectangle(null, DraftPen, new Rect(from, _dragTo).Normalize());
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (DrawnCommand is null || Source is null || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        _dragFrom = _dragTo = e.GetPosition(this);
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_dragFrom is null) return;
        _dragTo = e.GetPosition(this);
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_dragFrom is not { } from || Source is not { } source) return;
        _dragFrom = null;
        e.Pointer.Capture(null);
        InvalidateVisual();
        if (PictureFit.Box(new Rect(from, e.GetPosition(this)).Normalize(), PictureFit.Rect(Bounds.Size, source.Size, Fill)) is { } box
            && DrawnCommand?.CanExecute(box) == true)
            DrawnCommand.Execute(box);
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

    /// <summary>What a rectangle dragged on the control is as a box of the picture, cut to the picture.
    /// Null when it is too small to be meant (a click) or lies outside the picture.</summary>
    public static BoxMark? Box(Rect dragged, Rect picture)
    {
        if (picture.Width <= 0 || picture.Height <= 0) return null;
        var inside = dragged.Intersect(picture);
        if (inside.Width < 6 || inside.Height < 6) return null;
        return new BoxMark((inside.X - picture.X) / picture.Width, (inside.Y - picture.Y) / picture.Height,
            inside.Width / picture.Width, inside.Height / picture.Height);
    }
}
