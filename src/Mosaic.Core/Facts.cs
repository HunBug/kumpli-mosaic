namespace Mosaic.Core;

/// <summary>The kinds of fact a person can state. A new kind is added here, on purpose, when a tool kind needs it.</summary>
public static class FactKind
{
    /// <summary>"There is a face in this region" (yes) or "this is not a face" (no).</summary>
    public const string Face = "face";
    /// <summary>"The face in this region is this person" (yes) or "is not this person" (no).</summary>
    public const string Person = "person";

    /// <summary>"This person is in this photo", although no face of theirs is seen (from behind, covered, far away).
    /// About the whole photo; a region may say where. Tagged by hand: no tool finds it.</summary>
    public const string Present = "present";

    /// <summary>"The level of this photo is …" (see <see cref="Levels"/>): how much is to be seen. About the whole
    /// photo, always "yes", the level is the value. Held against what the whole-photo classifiers say.</summary>
    public const string Level = "level";

    /// <summary>"This region shows …" (yes) or "does not show …" (no); what, is the value, in the words a body
    /// detector uses ("female breast, exposed"). Held against the boxes such a detector gives.</summary>
    public const string Body = "body";

    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal) { Face, Person, Present, Level, Body };

    public static bool NeedsPerson(string kind) => kind is Person or Present;
    public static bool NeedsRegion(string kind) => kind is Face or Person or Body;
    /// <summary>These kinds say something in words; the others must not.</summary>
    public static bool NeedsValue(string kind) => kind is Level or Body;
}

/// <summary>How much of a body a photo shows, in four steps. Ours: every tool's own words are turned into these.</summary>
public static class Levels
{
    public const string None = "none";
    public const string Mild = "mild";
    public const string Nude = "nude";
    public const string Explicit = "explicit";
    /// <summary>What a tool says that only knows "plain or not": not none, and no more is known.</summary>
    public const string Nsfw = "nsfw";

    /// <summary>The levels a person can give, the lowest first.</summary>
    public static readonly IReadOnlyList<string> All = [None, Mild, Nude, Explicit];

    /// <summary>0 for none … 3 for explicit; null for anything else (also "nsfw", which has no place in the row).</summary>
    public static int? Rank(string? level) => level switch { None => 0, Mild => 1, Nude => 2, Explicit => 3, _ => null };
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

/// <summary>
/// The things of a body a box can be said to show, in the words the body detectors use (tools/nudenet-640m), so a
/// box drawn by hand and a box a tool found can be held against each other.
/// </summary>
public static class BodyLabels
{
    public static readonly IReadOnlyList<string> All =
    [
        "female breast, exposed", "female breast, covered", "female genitalia, exposed", "female genitalia, covered",
        "male genitalia, exposed", "buttocks, exposed", "buttocks, covered", "anus, exposed", "anus, covered",
        "male breast, exposed", "belly, exposed", "belly, covered", "armpits, exposed", "armpits, covered",
        "feet, exposed", "feet, covered",
    ];
}
