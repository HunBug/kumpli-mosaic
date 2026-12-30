namespace Mosaic.Core.Tests;

public class GroupingTests
{
    /// <summary>A vector of length 1 pointing mostly along one axis, a little off by <paramref name="tilt"/> along another.</summary>
    private static float[] Near(int axis, double tilt, int other = 3)
    {
        var v = new float[4];
        v[axis] = (float)Math.Cos(tilt);
        v[other == axis ? (axis + 1) % 4 : other] = (float)Math.Sin(tilt);
        return v;
    }

    [Fact]
    public void Faces_that_are_alike_form_groups_the_largest_first_and_a_stranger_stays_alone()
    {
        float[][] vectors =
        [
            Near(0, 0.0), Near(0, 0.1), Near(0, 0.2),                    // three of one person
            Near(1, 0.0), Near(1, 0.1), Near(1, 0.15), Near(1, 0.2),     // four of another
            Near(2, 0.0),                                                // seen once
        ];
        var groups = Grouping.ByDensity(vectors, maxDistance: 0.2, minSize: 3);
        Assert.Equal([1, 1, 1, 0, 0, 0, 0, Grouping.Alone], groups);
    }

    [Fact]
    public void Two_alike_are_not_a_group_when_three_are_asked_for()
    {
        var groups = Grouping.ByDensity([Near(0, 0.0), Near(0, 0.1), Near(1, 0.0)], maxDistance: 0.2, minSize: 3);
        Assert.All(groups, g => Assert.Equal(Grouping.Alone, g));
        Assert.Equal([0, 0, Grouping.Alone], Grouping.ByDensity([Near(0, 0.0), Near(0, 0.1), Near(1, 0.0)], 0.2, 2));
    }

    [Fact]
    public void A_stricter_distance_splits_what_a_looser_one_joins()
    {
        // Along a quarter turn in steps: with a loose bar each step links to the next, with a strict one none does.
        float[][] chain = [Near(0, 0.0, 1), Near(0, 0.5, 1), Near(0, 1.0, 1), Near(0, 1.5, 1)];
        Assert.Equal([0, 0, 0, 0], Grouping.ByDensity(chain, maxDistance: 0.15, minSize: 2));   // cos 0.5 = 0.878
        Assert.All(Grouping.ByDensity(chain, maxDistance: 0.05, minSize: 2), g => Assert.Equal(Grouping.Alone, g));
    }

    [Fact]
    public void Nothing_in_nothing_out() => Assert.Empty(Grouping.ByDensity([], 0.5, 3));
}
