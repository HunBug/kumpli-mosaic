using Mosaic.Core;

namespace Mosaic.Core.Tests;

public class ScoringTests
{
    private static readonly Box Left = new(0.10, 0.10, 0.20, 0.20);
    private static readonly Box Right = new(0.60, 0.10, 0.20, 0.20);
    private static readonly Box Low = new(0.40, 0.70, 0.20, 0.20);

    private static Box Nudged(Box box, double by = 0.02) => box with { X = box.X + by, Y = box.Y + by };

    [Fact]
    public void A_found_box_on_a_confirmed_face_is_right_even_when_drawn_a_little_differently()
    {
        var result = Scoring.Boxes([Nudged(Left), Nudged(Right)], [Left, Right], []);
        Assert.Equal(new BoxScore(2, 0, 0, 0), result.Score);
        Assert.Equal((1.0, 1.0), (result.Score.Precision, result.Score.Recall));
    }

    [Fact]
    public void A_confirmed_face_nobody_found_is_missed()
    {
        var result = Scoring.Boxes([Nudged(Left)], [Left, Right], []);
        Assert.Equal(new BoxScore(1, 0, 1, 0), result.Score);
        Assert.Equal([1], result.MissedFacts);
        Assert.Equal(0.5, result.Score.Recall);
    }

    [Fact]
    public void A_found_box_on_a_rejected_place_is_wrong()
    {
        var result = Scoring.Boxes([Nudged(Left), Nudged(Low)], [Left], [Low]);
        Assert.Equal(new BoxScore(1, 1, 0, 0), result.Score);
        Assert.Equal([Verdict.Right, Verdict.Wrong], result.Verdicts);
        Assert.Equal(0.5, result.Score.Precision);
    }

    [Fact]
    public void A_found_box_on_an_ignored_place_is_taken_out_of_the_count()
    {
        var result = Scoring.Boxes([Nudged(Left), Nudged(Low)], [Left], [], ignored: [Low]);
        Assert.Equal(new BoxScore(1, 0, 0, 0, 1), result.Score);
        Assert.Equal([Verdict.Right, Verdict.Ignored], result.Verdicts);
        Assert.Equal(1.0, result.Score.Precision);   // an ignored place is neither right nor wrong
    }

    [Fact]
    public void A_found_box_nobody_has_looked_at_counts_neither_way()
    {
        var result = Scoring.Boxes([Nudged(Left), Low], [Left], []);
        Assert.Equal(new BoxScore(1, 0, 0, 1), result.Score);
        Assert.Equal(1.0, result.Score.Precision);   // not punished for what was not checked
    }

    [Fact]
    public void Two_found_boxes_on_one_face_give_one_right_and_the_better_fit_wins()
    {
        var result = Scoring.Boxes([Nudged(Left, 0.05), Nudged(Left, 0.01)], [Left], []);
        Assert.Equal([Verdict.NotJudged, Verdict.Right], result.Verdicts);
        Assert.Equal(new BoxScore(1, 0, 0, 1), result.Score);
    }

    [Fact]
    public void Two_faces_close_together_are_each_matched_to_their_own_box()
    {
        var a = new Box(0.30, 0.30, 0.20, 0.20);
        var b = new Box(0.42, 0.30, 0.20, 0.20);   // overlaps a
        var result = Scoring.Boxes([Nudged(b, 0.01), Nudged(a, 0.01)], [a, b], []);
        Assert.Equal(new BoxScore(2, 0, 0, 0), result.Score);
    }

    [Fact]
    public void A_box_that_barely_touches_a_face_does_not_count_as_that_face()
    {
        var result = Scoring.Boxes([Nudged(Left, 0.15)], [Left], []);
        Assert.Equal(new BoxScore(0, 0, 1, 1), result.Score);
    }

    [Fact]
    public void Nothing_judged_gives_no_number_instead_of_a_misleading_one()
    {
        var result = Scoring.Boxes([Left], [], []);
        Assert.Null(result.Score.Precision);
        Assert.Null(result.Score.Recall);
        Assert.Equal(new BoxScore(3, 1, 1, 1), new BoxScore(1, 1, 0, 1) + new BoxScore(2, 0, 1, 0));
    }
}
