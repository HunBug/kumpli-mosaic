using MetadataExtractor;
using MetadataExtractor.Formats.Exif;
using MetadataExtractor.Formats.QuickTime;
using Mosaic.Core;

namespace Mosaic.Server.Archive;

/// <summary>What we read out of one archive file besides its hash.</summary>
public sealed record FileFacts(
    int? Width, int? Height, string? ImageError, IReadOnlyList<(string Source, DateTime Value, string? Detail)> Dates);

public static class FileFactsReader
{
    /// <param name="content">The whole file when the caller has read it already; else it is read from the path.</param>
    public static FileFacts Read(string fullPath, string mediaType, DateTime mtimeUtc, byte[]? content = null)
    {
        var dates = new List<(string, DateTime, string?)>();

        var (metadataDate, tag) = ReadMetadataDate(fullPath, mediaType, content);
        if (metadataDate is { } m) dates.Add((DateSource.Metadata, m, tag));
        if (FileNameDate.TryParse(fullPath) is { } n) dates.Add((DateSource.FileName, n, null));
        dates.Add((DateSource.FileSystem, DateTime.SpecifyKind(mtimeUtc, DateTimeKind.Unspecified), "UTC"));

        int? width = null, height = null;
        string? imageError = null;
        if (mediaType == MediaType.Photo)
        {
            try
            {
                // Reads the header only. Sizes are those of the upright image.
                using var image = content is null
                    ? NetVips.Image.NewFromFile(fullPath, access: NetVips.Enums.Access.Sequential)
                    : NetVips.Image.NewFromBuffer(content, access: NetVips.Enums.Access.Sequential);
                var turned = image.Contains("orientation") && image.Get("orientation") is int o && o >= 5;
                (width, height) = turned ? (image.Height, image.Width) : (image.Width, image.Height);
            }
            catch (NetVips.VipsException e)
            {
                imageError = FirstLine(e.Message);
            }
        }
        return new FileFacts(width, height, imageError, dates);
    }

    private static (DateTime?, string?) ReadMetadataDate(string fullPath, string mediaType, byte[]? content)
    {
        if (mediaType is not (MediaType.Photo or MediaType.Video)) return (null, null);
        try
        {
            using Stream stream = content is null ? ArchiveRoots.OpenRead(fullPath) : new MemoryStream(content, writable: false);
            var directories = ImageMetadataReader.ReadMetadata(stream);

            foreach (var exif in directories.OfType<ExifSubIfdDirectory>())
            {
                if (exif.TryGetDateTime(ExifDirectoryBase.TagDateTimeOriginal, out var taken))
                    return (Local(taken), "Exif DateTimeOriginal");
                if (exif.TryGetDateTime(ExifDirectoryBase.TagDateTimeDigitized, out var digitized))
                    return (Local(digitized), "Exif DateTimeDigitized");
            }
            foreach (var ifd0 in directories.OfType<ExifIfd0Directory>())
                if (ifd0.TryGetDateTime(ExifDirectoryBase.TagDateTime, out var changed))
                    return (Local(changed), "Exif DateTime");
            foreach (var movie in directories.OfType<QuickTimeMovieHeaderDirectory>())
                if (movie.TryGetDateTime(QuickTimeMovieHeaderDirectory.TagCreated, out var created) && created.Year > 1990)
                    return (Local(created), "QuickTime Created (UTC)");
        }
        catch (Exception e) when (e is ImageProcessingException or IOException)
        {
            // No readable metadata is normal for many files. The other date sources remain.
        }
        return (null, null);
    }

    private static DateTime Local(DateTime value) => DateTime.SpecifyKind(value, DateTimeKind.Unspecified);

    private static string FirstLine(string text)
    {
        var line = text.AsSpan().Trim();
        var end = line.IndexOfAny('\r', '\n');
        return (end < 0 ? line : line[..end]).ToString();
    }
}
