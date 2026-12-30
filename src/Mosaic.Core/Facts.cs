namespace Mosaic.Core;

/// <summary>The kinds of fact a person can state. A new kind is added here, on purpose, when a tool kind needs it.</summary>
public static class FactKind
{
    /// <summary>"There is a face in this region" (yes) or "this is not a face" (no).</summary>
    public const string Face = "face";
    /// <summary>"The face in this region is this person" (yes) or "is not this person" (no).</summary>
    public const string Person = "person";

    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal) { Face, Person };

    public static bool NeedsPerson(string kind) => kind == Person;
    public static bool NeedsRegion(string kind) => kind is Face or Person;
}

public static class FactAnswer
{
    public const string Yes = "yes";
    public const string No = "no";
    /// <summary>"Leave this out": something is here that should count neither for nor against a tool (too small,
    /// too blurred, one of a crowd). Nobody is asked about it again.</summary>
    public const string Ignore = "ignore";
    /// <summary>An undo: the fact it replaces no longer holds, and nothing is said instead.</summary>
    public const string Withdrawn = "withdrawn";
}
