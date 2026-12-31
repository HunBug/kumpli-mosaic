using Mosaic.Core;

namespace Mosaic.Core.Tests;

public class LevelScoringTests
{
    [Fact]
    public void A_tool_is_scored_for_each_level_or_more()
    {
        // The person: two plain photos, one mild, one nude, one explicit. The tool: one level too high on a plain
        // one, one too low on the nude one.
        LevelCase[] judged =
        [
            new("none", "none", 0.02), new("none", "mild", 0.60), new("mild", "mild", 0.70),
            new("nude", "mild", 0.80), new("explicit", "explicit", 0.99),
        ];
        var scores = LevelScoring.Score(judged);
        Assert.Equal(["mild", "nude", "explicit"], scores.Select(s => s.Cut));
        Assert.Equal((3, 1, 0), (scores[0].Right, scores[0].Wrong, scores[0].Missed));   // mild or more
        Assert.Equal((1, 0, 1), (scores[1].Right, scores[1].Wrong, scores[1].Missed));   // nude or more: the nude one was missed
        Assert.Equal((1, 0, 0), (scores[2].Right, scores[2].Wrong, scores[2].Missed));
        Assert.Equal((0.75, 1.0), (scores[0].Precision, scores[0].Recall));
        Assert.Equal(0.5, scores[1].Recall);
        // Sorted by score, the two photos that are nude or more come first: nothing better is possible.
        Assert.Equal(1.0, scores[1].AveragePrecision);
        // For "mild or more" the plain photo at 0.60 sits before nothing true: the three true ones are the first three.
        Assert.Equal(1.0, scores[0].AveragePrecision);
        Assert.Equal(0.6, LevelScoring.Exact(judged));
    }

    [Fact]
    public void A_tool_that_only_knows_plain_or_not_counts_as_yes_for_every_level()
    {
        LevelCase[] judged = [new("none", "nsfw", 0.9), new("mild", "nsfw", 0.7), new("explicit", "none", 0.1), new("nude", "nsfw", 0.95)];
        var scores = LevelScoring.Score(judged);
        Assert.Equal((2, 1, 1), (scores[0].Right, scores[0].Wrong, scores[0].Missed));
        Assert.Equal((1, 2, 1), (scores[1].Right, scores[1].Wrong, scores[1].Missed));   // nude or more: the mild one is now wrong
        Assert.Null(LevelScoring.Exact(judged));                                         // it gives no level to be exact about
        // nude or more, by score: nude (0.95) first, then two that are not, then the explicit one last: (1/1 + 2/4) / 2.
        Assert.Equal(0.75, scores[1].AveragePrecision);
    }

    [Fact]
    public void Nothing_judged_gives_no_numbers()
    {
        var scores = LevelScoring.Score([]);
        Assert.All(scores, s => Assert.Equal((null, null, null), (s.Precision, s.Recall, s.AveragePrecision)));
        Assert.Null(LevelScoring.Exact([]));
    }
}
