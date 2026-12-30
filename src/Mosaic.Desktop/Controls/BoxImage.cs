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
/// <param name="Current">The one being judged right now. It is lit and the rest of the picture is dimmed, so it is found at once.</param>
/// <param name="Ignored">With <paramref name="Verified"/>: a person said "leave this out".</param>
/// <param name="Side">When two runs are compared: which of them guessed this. Otherwise <see cref="BoxSide.Both"/>.</param>
public sealed record BoxMark(double X, double Y, double Width, double Height, string? Label = null, bool Verified = false, BoxSide Side = BoxSide.Both, bool Rejected = false, bool Current = false, bool Ignored = false);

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
    private static readonly Pen IgnoredPen = new(new SolidColorBrush(Color.FromRgb(0x9E, 0x9E, 0x9E)), 2);
    private static readonly Pen HaloPen = new(Brushes.White, 1.5);
    private static readonly IBrush Dim = new SolidColorBrush(Color.FromArgb(0x8C, 0, 0, 0));
    private static readonly Pen DraftPen = new(Brushes.White, 1.5, new DashStyle([2, 2], 0));
    private static readonly IBrush LabelBack = new SolidColorBrush(Color.FromArgb(0xC0, 0, 0, 0));

    /// <summary>When set, a box can be drawn on the picture with the mouse; the command gets it as a <see cref="BoxMark"/>.</summary>
    public static readonly StyledProperty<ICommand?> DrawnCommandProperty = AvaloniaProperty.Register<BoxImage, ICommand?>(nameof(DrawnCommand));

    public ICommand? DrawnCommand { get => GetValue(DrawnCommandProperty); set => SetValue(DrawnCommandProperty, value); }

    /// <summary>When set, a click on a box gives that box to the command (the smallest one under the pointer).</summary>
    public static readonly StyledProperty<ICommand?> PickedCommandProperty = AvaloniaProperty.Register<BoxImage, ICommand?>(nameof(PickedCommand));

    public ICommand? PickedCommand { get => GetValue(PickedCommandProperty); set => SetValue(PickedCommandProperty, value); }

    /// <summary>Show the picture with its levels set right (see <see cref="Levels"/>).</summary>
    public static readonly StyledProperty<bool> LightenProperty = AvaloniaProperty.Register<BoxImage, bool>(nameof(Lighten));

    public bool Lighten { get => GetValue(LightenProperty); set => SetValue(LightenProperty, value); }

    /// <summary>Zoom to the current box by itself, whenever the picture or the boxes change.</summary>
    public static readonly StyledProperty<bool> CloseUpProperty = AvaloniaProperty.Register<BoxImage, bool>(nameof(CloseUp));

    public bool CloseUp { get => GetValue(CloseUpProperty); set => SetValue(CloseUpProperty, value); }

    public const double MaxZoom = 12;

    /// <summary>After a click on a box was given to <see cref="PickedCommand"/>: the box, and the keys held down with the click.</summary>
    public event Action<BoxMark, KeyModifiers>? PickedWith;

    private Point? _dragFrom;
    private Point _dragTo;
    private Point? _panFrom;
    private (Bitmap Of, Bitmap? Lit)? _lightened;

    /// <summary>How much the picture is enlarged (1: fitted whole), and the point of it (as fractions) in the middle.</summary>
    public double Zoom { get; private set; } = 1;
    public Point Middle { get; private set; } = new(0.5, 0.5);

    static BoxImage()
    {
        AffectsRender<BoxImage>(SourceProperty, BoxesProperty, FillProperty, LightenProperty);
        AffectsMeasure<BoxImage>(SourceProperty);
        ClipToBoundsProperty.OverrideDefaultValue<BoxImage>(true);
    }

    public Bitmap? Source { get => GetValue(SourceProperty); set => SetValue(SourceProperty, value); }
    public IReadOnlyList<BoxMark>? Boxes { get => GetValue(BoxesProperty); set => SetValue(BoxesProperty, value); }
    public bool Fill { get => GetValue(FillProperty); set => SetValue(FillProperty, value); }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == SourceProperty)
        {
            _lightened = null;
            Frame(whole: true);
        }
        else if (change.Property == BoxesProperty || change.Property == CloseUpProperty) Frame(whole: change.Property == CloseUpProperty);
    }

    /// <summary>Sets what part of the picture is shown: with close-up the current box with room around it; otherwise
    /// the whole picture when asked, or what the hand has set.</summary>
    private void Frame(bool whole)
    {
        if (CloseUp && !Fill && Boxes?.FirstOrDefault(box => box.Current) is { } current)
            (Zoom, Middle) = PictureFit.CloseUp(current, MaxZoom);
        else if (whole) (Zoom, Middle) = (1, new Point(0.5, 0.5));
        InvalidateVisual();
    }

    /// <summary>Where the picture is drawn now: fitted, then enlarged and moved.</summary>
    private Rect Picture(Size source) => PictureFit.Zoomed(PictureFit.Rect(Bounds.Size, source, Fill), Bounds.Size, Zoom, Middle);

    private Bitmap Shown(Bitmap source)
    {
        if (!Lighten) return source;
        if (_lightened is not { } made || !ReferenceEquals(made.Of, source)) _lightened = made = (source, Levels.Lighten(source));
        return made.Lit ?? source;
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (Fill || Source is not { } source || e.Delta.Y == 0) return;   // a tile in a list: the wheel scrolls the list
        var before = Picture(source.Size);
        if (before.Width <= 0) return;
        var at = e.GetPosition(this);
        // The point under the pointer stays under the pointer.
        var under = new Point((at.X - before.X) / before.Width, (at.Y - before.Y) / before.Height);
        Zoom = Math.Clamp(Zoom * Math.Pow(1.25, e.Delta.Y), 1, MaxZoom);
        var fit = PictureFit.Rect(Bounds.Size, source.Size, false);
        Middle = new Point(under.X - (at.X - Bounds.Width / 2) / (fit.Width * Zoom), under.Y - (at.Y - Bounds.Height / 2) / (fit.Height * Zoom));
        Middle = PictureFit.MiddleOf(Picture(source.Size), Bounds.Size);
        InvalidateVisual();
        e.Handled = true;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        if (Source is not { } source) return default;
        if (double.IsInfinity(availableSize.Width) || double.IsInfinity(availableSize.Height)) return source.Size;
        return Fill ? availableSize : PictureFit.Rect(availableSize, source.Size, false).Size;
    }

    public override void Render(DrawingContext context)
    {
        if (Source is not { } source) return;
        var picture = Picture(source.Size);
        var shown = Shown(source);
        context.DrawImage(shown, new Rect(shown.Size), picture);

        var boxes = Boxes ?? [];
        Rect On(BoxMark box) => new(picture.X + box.X * picture.Width, picture.Y + box.Y * picture.Height,
            box.Width * picture.Width, box.Height * picture.Height);
        static Pen PenOf(BoxMark box) => box.Verified ? (box.Rejected ? RejectedPen : box.Ignored ? IgnoredPen : VerifiedPen)
            : box.Side == BoxSide.OnlyFirst ? OnlyFirstPen : box.Side == BoxSide.OnlySecond ? OnlySecondPen : GuessPen;

        // One box is being judged: everything but it is dimmed, the other boxes are drawn thin and without
        // words, so the eye lands on the one in question even among a hundred.
        var current = boxes.FirstOrDefault(box => box.Current);
        if (current is not null)
        {
            var lit = On(current).Inflate(3).Intersect(picture);
            context.FillRectangle(Dim, new Rect(picture.X, picture.Y, picture.Width, Math.Max(0, lit.Y - picture.Y)));
            context.FillRectangle(Dim, new Rect(picture.X, lit.Bottom, picture.Width, Math.Max(0, picture.Bottom - lit.Bottom)));
            context.FillRectangle(Dim, new Rect(picture.X, lit.Y, Math.Max(0, lit.X - picture.X), lit.Height));
            context.FillRectangle(Dim, new Rect(lit.Right, lit.Y, Math.Max(0, picture.Right - lit.Right), lit.Height));
        }

        foreach (var box in boxes)
        {
            var rect = On(box);
            var pen = PenOf(box);
            if (current is not null && !box.Current)
            {
                context.DrawRectangle(null, new Pen(pen.Brush, 1, pen.DashStyle), rect);
                continue;
            }
            if (box.Current)
            {
                context.DrawRectangle(null, new Pen(pen.Brush, 3, pen.DashStyle), rect);
                context.DrawRectangle(null, HaloPen, rect.Inflate(3));
                // A very small one also gets a ring, to be seen from afar.
                if (rect.Width < 28 || rect.Height < 28) context.DrawEllipse(null, HaloPen, rect.Center, 24, 24);
            }
            else context.DrawRectangle(null, pen, rect);
            if (Fill || string.IsNullOrEmpty(box.Label)) continue;   // tiles are too small for words
            var text = new FormattedText(box.Label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                Typeface.Default, 12, Brushes.White);
            var at = new Point(rect.X, Math.Max(picture.Y, rect.Y - text.Height - (box.Current ? 6 : 2)));
            context.FillRectangle(LabelBack, new Rect(at, new Size(text.Width + 6, text.Height + 2)));
            context.DrawText(text, at + new Vector(3, 1));
        }
        if (_dragFrom is { } from) context.DrawRectangle(null, DraftPen, new Rect(from, _dragTo).Normalize());
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var point = e.GetCurrentPoint(this).Properties;
        if (!Fill && Source is not null && (point.IsRightButtonPressed || point.IsMiddleButtonPressed))
        {
            if (e.ClickCount >= 2) Frame(whole: true);
            else
            {
                _panFrom = e.GetPosition(this);
                e.Pointer.Capture(this);
            }
            e.Handled = true;
            return;
        }
        if ((DrawnCommand is null && PickedCommand is null) || Source is null || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        _dragFrom = _dragTo = e.GetPosition(this);
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_panFrom is { } pan && Source is { } source)
        {
            var now = e.GetPosition(this);
            var picture = Picture(source.Size);
            if (picture.Width > 0)
                Middle = PictureFit.MiddleOf(picture.Translate(now - pan), Bounds.Size);
            Middle = PictureFit.MiddleOf(Picture(source.Size), Bounds.Size);   // not past the edges
            _panFrom = now;
            InvalidateVisual();
            return;
        }
        if (_dragFrom is null) return;
        _dragTo = e.GetPosition(this);
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_panFrom is not null)
        {
            _panFrom = null;
            e.Pointer.Capture(null);
            return;
        }
        if (_dragFrom is not { } from || Source is not { } source) return;
        _dragFrom = null;
        e.Pointer.Capture(null);
        InvalidateVisual();
        var picture = Picture(source.Size);
        var to = e.GetPosition(this);
        if (PictureFit.Box(new Rect(from, to).Normalize(), picture) is { } box)
        {
            if (DrawnCommand?.CanExecute(box) == true) DrawnCommand.Execute(box);
        }
        else if (PictureFit.Picked(Boxes ?? [], to, picture) is { } picked && PickedCommand?.CanExecute(picked) == true)
        {
            PickedCommand.Execute(picked);
            PickedWith?.Invoke(picked, e.KeyModifiers);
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

    /// <summary>The fitted picture, enlarged and placed so that the point <paramref name="middle"/> of it (as fractions)
    /// is in the middle of the control; but never moved so far that an edge of the picture comes inside its fitted place.</summary>
    public static Rect Zoomed(Rect fit, Size control, double zoom, Point middle)
    {
        if (zoom <= 1 || fit.Width <= 0 || fit.Height <= 0) return fit;
        var size = fit.Size * zoom;
        var x = Math.Clamp(control.Width / 2 - middle.X * size.Width, fit.Right - size.Width, fit.X);
        var y = Math.Clamp(control.Height / 2 - middle.Y * size.Height, fit.Bottom - size.Height, fit.Y);
        return new Rect(x, y, size.Width, size.Height);
    }

    /// <summary>The point of the picture (as fractions) that is in the middle of the control.</summary>
    public static Point MiddleOf(Rect picture, Size control) => picture.Width <= 0 || picture.Height <= 0 ? new Point(0.5, 0.5)
        : new Point((control.Width / 2 - picture.X) / picture.Width, (control.Height / 2 - picture.Y) / picture.Height);

    /// <summary>The zoom and the middle that show a box with room around it: it takes about a third of the picture.</summary>
    public static (double Zoom, Point Middle) CloseUp(BoxMark box, double maxZoom) =>
        (Math.Clamp(0.33 / Math.Max(Math.Max(box.Width, box.Height), 0.001), 1, maxZoom), new Point(box.X + box.Width / 2, box.Y + box.Height / 2));

    /// <summary>The box a click at this point of the control means: the smallest one it is inside. Small
    /// boxes get a few pixels of room, they are hard to hit.</summary>
    public static BoxMark? Picked(IReadOnlyList<BoxMark> boxes, Point at, Rect picture)
    {
        if (picture.Width <= 0 || picture.Height <= 0) return null;
        return boxes
            .Where(box => new Rect(picture.X + box.X * picture.Width, picture.Y + box.Y * picture.Height,
                box.Width * picture.Width, box.Height * picture.Height).Inflate(4).Contains(at))
            .OrderBy(box => box.Width * box.Height).FirstOrDefault();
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
