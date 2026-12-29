namespace Mosaic.Core;

/// <summary>Where a date of an asset came from. We keep every source and never "fix" one silently.</summary>
public static class DateSource
{
    /// <summary>Written by the camera or phone into the file (EXIF and similar).</summary>
    public const string Metadata = "metadata";
    /// <summary>Read from the file name, for example IMG_20140718_103000.jpg.</summary>
    public const string FileName = "filename";
    /// <summary>The file system's "last changed" time. Often wrong after copying.</summary>
    public const string FileSystem = "filesystem";

    /// <summary>Most trusted first.</summary>
    public static readonly IReadOnlyList<string> ByTrust = [Metadata, FileName, FileSystem];
}
