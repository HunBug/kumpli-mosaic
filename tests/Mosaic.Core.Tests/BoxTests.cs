using Mosaic.Core;

namespace Mosaic.Core.Tests;

public class BoxTests
{
    [Fact]
    public void Overlap_is_one_for_the_same_box_and_zero_for_boxes_apart()
    {
        var box = new Box(0.2, 0.2, 0.4, 0.4);
        Assert.Equal(1, box.Overlap(box), 9);
        Assert.Equal(0, box.Overlap(new Box(0.7, 0.7, 0.2, 0.2)));
        Assert.Equal(0, box.Overlap(new Box(0.6, 0.2, 0.2, 0.2)));   // touching edges share nothing
    }

    [Fact]
    public void Overlap_is_shared_area_over_joined_area()
    {
        // Two 0.4 x 0.4 boxes shifted by half a width: they share 0.08, together they cover 0.24.
        Assert.Equal(1.0 / 3, new Box(0.0, 0.0, 0.4, 0.4).Overlap(new Box(0.2, 0.0, 0.4, 0.4)), 9);
        // A small box inside a large one.
        Assert.Equal(0.25, new Box(0, 0, 0.4, 0.4).Overlap(new Box(0.1, 0.1, 0.2, 0.2)), 9);
    }

    [Theory]
    [InlineData(0, 0, 1, 1, true)]
    [InlineData(0.1, 0.1, 0.5, 0.5, true)]
    [InlineData(0.9, 0.9, 0.5, 0.5, false)]     // sticks out
    [InlineData(-0.1, 0, 0.5, 0.5, false)]
    [InlineData(0.1, 0.1, 0, 0.5, false)]       // no width
    [InlineData(0.1, 0.1, double.NaN, 0.5, false)]
    [InlineData(120, 80, 300, 200, false)]      // pixels, not fractions
    public void Only_boxes_inside_the_picture_are_usable(double x, double y, double w, double h, bool usable) =>
        Assert.Equal(usable, new Box(x, y, w, h).Problem() is null);
}
