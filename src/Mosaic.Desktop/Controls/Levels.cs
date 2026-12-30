using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace Mosaic.Desktop.Controls;

/// <summary>
/// "Lighten": the levels of a picture set right for the eye, so a dark photo or a face in the shade can be
/// seen. Only what is shown changes; the file, the cache and what a tool gets stay as they are.
/// </summary>
public static class Levels
{
    /// <summary>
    /// The new value for every brightness 0…255, from how often each occurs. The darkest and the lightest
    /// half per cent are cut off and the rest is stretched over the whole range; then the middle is lifted
    /// (or, for a washed-out picture, a little lowered) until half of the picture is lighter than the mid grey.
    /// </summary>
    public static byte[] Curve(IReadOnlyList<long> histogram)
    {
        var curve = new byte[256];
        var total = histogram.Sum();
        int At(double part)
        {
            long seen = 0;
            for (var i = 0; i < 256; i++)
            {
                seen += histogram[i];
                if (seen >= total * part) return i;
            }
            return 255;
        }
        var (low, middle, high) = (At(0.005), At(0.5), At(0.995));
        if (total == 0 || high - low < 8)
        {
            // Nothing to stretch (one flat colour): leave it alone.
            for (var i = 0; i < 256; i++) curve[i] = (byte)i;
            return curve;
        }
        var mid = Math.Clamp((middle - low) / (double)(high - low), 0.02, 0.98);
        var gamma = Math.Clamp(Math.Log(0.5) / Math.Log(mid), 0.4, 1.3);
        for (var i = 0; i < 256; i++)
        {
            var value = Math.Clamp((i - low) / (double)(high - low), 0, 1);
            curve[i] = (byte)Math.Round(Math.Pow(value, gamma) * 255);
        }
        return curve;
    }

    /// <summary>A lightened copy of the picture. Null when it cannot be made; then the picture is shown as it is.</summary>
    public static Bitmap? Lighten(Bitmap source)
    {
        try
        {
            var size = source.PixelSize;
            if (size.Width <= 0 || size.Height <= 0) return null;
            // Photos are decoded to four bytes a point; in which order the colours come matters little here.
            if (source.Format is not { } format || (format != PixelFormats.Bgra8888 && format != PixelFormats.Rgba8888)) return null;
            var copy = new WriteableBitmap(size, new Vector(96, 96), format, source.AlphaFormat ?? AlphaFormat.Premul);
            using var frame = copy.Lock();
            source.CopyPixels(new PixelRect(size), frame.Address, frame.RowBytes * size.Height, frame.RowBytes);
            var row = new byte[size.Width * 4];
            var histogram = new long[256];
            for (var y = 0; y < size.Height; y++)
            {
                Marshal.Copy(frame.Address + y * frame.RowBytes, row, 0, row.Length);
                for (var x = 0; x < row.Length; x += 4) histogram[(row[x] * 29 + row[x + 1] * 150 + row[x + 2] * 77) >> 8]++;
            }
            var curve = Curve(histogram);
            for (var y = 0; y < size.Height; y++)
            {
                Marshal.Copy(frame.Address + y * frame.RowBytes, row, 0, row.Length);
                for (var x = 0; x < row.Length; x += 4)
                    (row[x], row[x + 1], row[x + 2]) = (curve[row[x]], curve[row[x + 1]], curve[row[x + 2]]);
                Marshal.Copy(row, 0, frame.Address + y * frame.RowBytes, row.Length);
            }
            return copy;
        }
        catch (Exception e) when (e is NotSupportedException or InvalidOperationException or ArgumentException)
        {
            return null;
        }
    }
}
