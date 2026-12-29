namespace Mosaic.Server;

/// <summary>Settings of the server, from the "Mosaic" section of the configuration.</summary>
public sealed class MosaicOptions
{
    public const string Section = "Mosaic";

    /// <summary>Postgres connection string.</summary>
    public string Database { get; set; } = "";

    /// <summary>Named places in the archive: name to folder. The server only ever reads them.</summary>
    public Dictionary<string, string> ArchiveRoots { get; set; } = new(StringComparer.Ordinal);

    /// <summary>Where files we make are kept. Never inside an archive root.</summary>
    public string DerivedDir { get; set; } = "";

    /// <summary>Where the plain-file copy of human-verified facts is kept.</summary>
    public string FactsDir { get; set; } = "";

    /// <summary>When set, every request except /health must carry it as a bearer token.</summary>
    public string? ApiToken { get; set; }

    /// <summary>How long a runner may hold an item before it is given to another one.</summary>
    public int LeaseSeconds { get; set; } = 600;

    /// <summary>How often an item is tried before it is marked failed.</summary>
    public int MaxAttempts { get; set; } = 3;
}
