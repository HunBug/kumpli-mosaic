namespace Mosaic.Core;

/// <summary>The four kinds of media Mosaic works on, plus "other" for files it only records.</summary>
public static class MediaType
{
    public const string Photo = "photo";
    public const string Video = "video";
    public const string Audio = "audio";
    public const string Text = "text";
    public const string Other = "other";

    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal) { Photo, Video, Audio, Text, Other };

    private static readonly Dictionary<string, string> ByExtension = Build();

    private static Dictionary<string, string> Build()
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        void Add(string type, params string[] extensions)
        {
            foreach (var e in extensions) map[e] = type;
        }
        Add(Photo, ".jpg", ".jpeg", ".png", ".heic", ".heif", ".gif", ".bmp", ".tif", ".tiff", ".webp", ".avif",
            ".dng", ".cr2", ".cr3", ".nef", ".arw", ".orf", ".rw2", ".raf");
        Add(Video, ".mp4", ".mov", ".avi", ".mkv", ".3gp", ".3g2", ".mpg", ".mpeg", ".wmv", ".m4v", ".mts", ".m2ts",
            ".webm", ".flv", ".vob");
        Add(Audio, ".mp3", ".wav", ".m4a", ".aac", ".flac", ".ogg", ".opus", ".amr", ".wma");
        Add(Text, ".txt", ".md", ".rtf", ".odt", ".doc", ".docx", ".pdf", ".html", ".htm", ".xml", ".json", ".csv");
        return map;
    }

    /// <summary>The media type of a file, judged by the ending of its name only.</summary>
    public static string FromFileName(string fileName) =>
        ByExtension.TryGetValue(Path.GetExtension(fileName), out var type) ? type : Other;
}
