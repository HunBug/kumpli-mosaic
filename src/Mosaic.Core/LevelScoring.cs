namespace Mosaic.Core;

/// <summary>One photo a person gave a level, with what a tool said of it.</summary>
/// <param name="Truth">The level the person gave.</param>
/// <param name="Said">The tool's level: one of ours, or "nsfw" from a tool that only knows "plain or not".</param>
/// <param name="Score">How sure the tool is that the photo is not plain, 0 … 1.</param>
public readonly record struct LevelCase(string Truth, string Said, double Score);

/// <summary>
/// How well a tool finds the photos of a level or above. "Right": the tool said so and the person too;
/// "wrong": only the tool; "missed": only the person.
/// </summary>
/// <param name="Cut">The level asked about: "mild" means "mild or more".</param>
/// <param name="AveragePrecision">How well the tool's score sorts such photos to the front, 0 … 1 (1: all of them
/// come before every other photo). Null when the person gave no photo this level or above.</param>
public sealed record LevelScore(string Cut, int Right, int Wrong, int Missed, double? AveragePrecision)
{
    public double? Precision => Right + Wrong == 0 ? null : (double)Right / (Right + Wrong);
    public double? Recall => Right + Missed == 0 ? null : (double)Right / (Right + Missed);
}

/// <summary>
/// Whole-photo levels held against what a person said. The one place that decides it, for every tool alike.
/// Only photos a person gave a level count; what nobody has looked at says nothing for or against a tool.
/// </summary>
public static class LevelScoring
{
    /// <summary>Does a tool that said this mean "this level or more"? A plain "nsfw" counts as yes for every level above none.</summary>
    public static bool Says(string? said, int cut) => cut <= 0 || said == Levels.Nsfw || Levels.Rank(said) >= cut;

    /// <summary>One score per level above none: "mild or more", "nude or more", "explicit".</summary>
    public static IReadOnlyList<LevelScore> Score(IReadOnlyCollection<LevelCase> judged)
    {
        var scores = new List<LevelScore>();
        for (var cut = 1; cut < Levels.All.Count; cut++)
        {
            int right = 0, wrong = 0, missed = 0;
            foreach (var one in judged)
            {
                var (is_, says) = (Levels.Rank(one.Truth) >= cut, Says(one.Said, cut));
                if (is_ && says) right++;
                else if (says) wrong++;
                else if (is_) missed++;
            }
            // By the tool's score, the surest first: of the photos down to each true one, the share that are true.
            int seen = 0, hits = 0;
            double sum = 0;
            foreach (var one in judged.OrderByDescending(one => one.Score))
            {
                seen++;
                if (!(Levels.Rank(one.Truth) >= cut)) continue;
                hits++;
                sum += (double)hits / seen;
            }
            scores.Add(new LevelScore(Levels.All[cut], right, wrong, missed, hits == 0 ? null : sum / hits));
        }
        return scores;
    }

    /// <summary>The share of photos where the tool said exactly the person's level. Null for a tool that only
    /// knows "plain or not", and when nothing is judged.</summary>
    public static double? Exact(IReadOnlyCollection<LevelCase> judged) =>
        judged.Count == 0 || judged.Any(one => Levels.Rank(one.Said) is null) ? null
            : (double)judged.Count(one => one.Said == one.Truth) / judged.Count;
}
