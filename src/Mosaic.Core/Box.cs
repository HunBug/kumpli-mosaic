namespace Mosaic.Core;

/// <summary>
/// A box in a picture, as fractions of the upright picture's width and height: (0,0) is the top left
/// corner, (1,1) the bottom right. So a box means the same at every size of the picture.
/// </summary>
public readonly record struct Box(double X, double Y, double Width, double Height)
{
    private const double Slack = 1e-6;

    public double Area => Width * Height;

    /// <summary>Why this is not a usable box, or null when it is one.</summary>
    public string? Problem()
    {
        if (!double.IsFinite(X) || !double.IsFinite(Y) || !double.IsFinite(Width) || !double.IsFinite(Height))
            return "A box needs four real numbers.";
        if (Width <= 0 || Height <= 0) return "A box needs a width and a height above zero.";
        if (X < -Slack || Y < -Slack || X + Width > 1 + Slack || Y + Height > 1 + Slack)
            return "A box must lie inside the picture: all values are fractions between 0 and 1.";
        return null;
    }

    /// <summary>How much two boxes cover each other: 0 not at all, 1 exactly the same (intersection over union).</summary>
    public double Overlap(Box other)
    {
        var width = Math.Min(X + Width, other.X + other.Width) - Math.Max(X, other.X);
        var height = Math.Min(Y + Height, other.Y + other.Height) - Math.Max(Y, other.Y);
        // Boxes that only touch share nothing; rounding must not turn that into a sliver.
        if (width <= Slack || height <= Slack) return 0;
        var shared = width * height;
        // Rounding can lift the same box against itself a hair above 1.
        return Math.Min(1, shared / (Area + other.Area - shared));
    }

    public static Box? FromArray(IReadOnlyList<double>? values) =>
        values is { Count: 4 } ? new Box(values[0], values[1], values[2], values[3]) : null;
}
