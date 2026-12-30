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

    [Fact]
    public void Whispers_groups_the_same_clear_cases_and_drops_groups_that_are_too_small()
    {
        float[][] vectors =
        [
            Near(0, 0.0), Near(0, 0.1), Near(0, 0.2),
            Near(1, 0.0), Near(1, 0.1), Near(1, 0.15), Near(1, 0.2),
            Near(2, 0.0), Near(2, 0.1),                                   // only two of this one
        ];
        Assert.Equal([1, 1, 1, 0, 0, 0, 0, Grouping.Alone, Grouping.Alone], Grouping.ByWhispers(vectors, maxDistance: 0.2, minSize: 3));
        Assert.Equal([1, 1, 1, 0, 0, 0, 0, 2, 2], Grouping.ByWhispers(vectors, maxDistance: 0.2, minSize: 2));
        Assert.Equal(Grouping.ByWhispers(vectors, 0.2, 2), Grouping.ByWhispers(vectors, 0.2, 2));   // the same every time
    }

    [Fact]
    public void A_face_between_two_people_joins_them_for_density_but_not_for_whispers()
    {
        // Two people a quarter turn apart, and one blurred face halfway that is near the edge of both.
        float[][] vectors =
        [
            Near(0, 0.00, 1), Near(0, 0.05, 1), Near(0, 0.10, 1), Near(0, 0.30, 1),
            Near(0, 0.70, 1),                                                         // the one in between
            Near(0, 1.10, 1), Near(0, 1.30, 1), Near(0, 1.35, 1), Near(0, 1.40, 1),
        ];
        var density = Grouping.ByDensity(vectors, maxDistance: 0.08, minSize: 2);    // cos 0.4 = 0.921: reaches 0.4 apart
        Assert.Single(density.Distinct());                                            // one long chain: everybody in one group
        var whispers = Grouping.ByWhispers(vectors, maxDistance: 0.08, minSize: 2);
        Assert.Equal(2, whispers.Where(g => g != Grouping.Alone).Distinct().Count());
        Assert.NotEqual(whispers[0], whispers[8]);
    }

    [Fact]
    public void Two_groupings_differ_only_where_a_face_is_put_differently()
    {
        // The same groups under other numbers are not a difference; a face moved, or left alone by one, is.
        int[] first = [0, 0, 0, 1, 1, 1, Grouping.Alone, 2, 2];
        int[] second = [5, 5, 3, 3, 3, 3, Grouping.Alone, Grouping.Alone, Grouping.Alone];
        Assert.Equal([false, false, true, false, false, false, false, true, true], Grouping.Differs(first, second));
    }

    [Fact]
    public void A_grouping_is_scored_on_the_pairs_of_named_faces()
    {
        // Persons 7, 7, 7, 8, 8. The grouping put a 7 and an 8 together and left one 7 out.
        var score = Grouping.Score([0, 0, Grouping.Alone, 0, 1], [7, 7, 7, 8, 8]);
        Assert.Equal(new GroupScore(Right: 1, WronglyJoined: 2, WronglySplit: 3), score);
        Assert.Equal((1 / 3.0, 0.25), (score.Precision, score.Recall));
        Assert.Null(Grouping.Score([], []).Precision);
    }

    [Fact]
    public void Many_vectors_are_grouped_through_cells_and_give_the_same_groups_as_comparing_every_pair()
    {
        // 40 people, 60 faces each, in 64 dimensions: a point for the person, noise for the face.
        var random = new Random(3);
        float[] Unit(Func<int, double> value)
        {
            var v = Enumerable.Range(0, 64).Select(i => (float)value(i)).ToArray();
            var length = MathF.Sqrt(v.Sum(x => x * x));
            return [.. v.Select(x => x / length)];
        }
        var people = Enumerable.Range(0, 40).Select(_ => Unit(_ => random.NextDouble() * 2 - 1)).ToArray();
        var faces = Enumerable.Range(0, 2400).Select(n => Unit(i => people[n % 40][i] + (random.NextDouble() * 2 - 1) * 0.12)).ToList();

        var exact = Grouping.ByDensity(faces, 0.35, 3);
        var cells = Grouping.ByDensity(faces, 0.35, 3, exactUpTo: 0);
        Assert.Equal(40, exact.Distinct().Count());
        Assert.All(Enumerable.Range(0, 2400), n => Assert.Equal(exact[n % 40], exact[n]));   // one group a person
        Assert.Equal(exact, cells);
        Assert.Equal(Grouping.ByWhispers(faces, 0.35, 3), Grouping.ByWhispers(faces, 0.35, 3, exactUpTo: 0));

        // Nearly every pair of neighbours is found, and every one found is found from both sides.
        var near = Grouping.NeighboursByCells(faces, 0.35);
        var pairs = near.Sum(list => list.Count);
        Assert.InRange(pairs, 2400 * 59 * 0.98, 2400 * 59);
        Assert.All(Enumerable.Range(0, 2400), a => Assert.All(near[a], n => Assert.Contains(near[n.Other], back => back.Other == a)));
    }
}
