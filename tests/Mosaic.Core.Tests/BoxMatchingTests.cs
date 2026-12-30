using Mosaic.Core;

namespace Mosaic.Core.Tests;

public class BoxMatchingTests
{
    private static readonly Box Left = new(0.10, 0.10, 0.20, 0.20);
    private static readonly Box Right = new(0.60, 0.10, 0.20, 0.20);

    [Fact]
    public void The_same_faces_drawn_a_little_differently_are_pairs()
    {
        var match = BoxMatching.Match([Left, Right], [Right with { X = 0.61 }, Left with { Width = 0.22 }]);

        Assert.Equal([(0, 1), (1, 0)], match.Pairs.Select(p => (p.First, p.Second)).Order());
        Assert.All(match.Pairs, pair => Assert.InRange(pair.Overlap, 0.8, 1.0));
        Assert.Empty(match.OnlyFirst);
        Assert.Empty(match.OnlySecond);
    }

    [Fact]
    public void What_only_one_side_has_is_listed_for_that_side()
    {
        var match = BoxMatching.Match([Left, Right], [Left, new Box(0.4, 0.6, 0.1, 0.1)]);

        Assert.Equal((0, 0, 1.0), (match.Pairs.Single().First, match.Pairs.Single().Second, match.Pairs.Single().Overlap));
        Assert.Equal([1], match.OnlyFirst);
        Assert.Equal([1], match.OnlySecond);
    }

    [Fact]
    public void Two_boxes_on_one_face_pair_once_and_the_closer_one_wins()
    {
        var loose = new Box(0.08, 0.08, 0.26, 0.26);
        var match = BoxMatching.Match([loose, Left], [Left]);

        Assert.Equal((1, 0), (match.Pairs.Single().First, match.Pairs.Single().Second));
        Assert.Equal([0], match.OnlyFirst);
    }

    [Fact]
    public void The_bar_decides_what_counts_as_the_same()
    {
        var shifted = Left with { X = 0.20 };   // half of the box is shared: overlap one third
        Assert.Empty(BoxMatching.Match([Left], [shifted]).Pairs);
        Assert.Single(BoxMatching.Match([Left], [shifted], minOverlap: 0.3).Pairs);
    }

    [Fact]
    public void Empty_lists_are_fine()
    {
        var match = BoxMatching.Match([], [Left]);
        Assert.Empty(match.Pairs);
        Assert.Equal([0], match.OnlySecond);
    }
}
