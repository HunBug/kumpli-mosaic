namespace Mosaic.Worker;

/// <summary>Settings of a runner, from the "Worker" section of the configuration.</summary>
public sealed class WorkerOptions
{
    public const string Section = "Worker";

    /// <summary>The server's address.</summary>
    public string Server { get; set; } = "http://127.0.0.1:5270";

    public string? Token { get; set; }

    /// <summary>How this runner is called. Empty: the machine's name.</summary>
    public string Name { get; set; } = "";

    /// <summary>The folder that holds one folder per tool.</summary>
    public string ToolsDir { get; set; } = "";

    /// <summary>Where files are kept while they are worked on. Emptied item by item.</summary>
    public string WorkDir { get; set; } = "";

    /// <summary>How many items to take at once.</summary>
    public int Batch { get; set; } = 2;

    /// <summary>How long to wait before asking again when there was no work.</summary>
    public double IdleSeconds { get; set; } = 3;
}
