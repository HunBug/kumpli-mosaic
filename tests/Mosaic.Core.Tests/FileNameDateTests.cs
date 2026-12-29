using Mosaic.Core;

namespace Mosaic.Core.Tests;

public class FileNameDateTests
{
    [Theory]
    [InlineData("IMG_20140718_103000.jpg", 2014, 7, 18, 10, 30, 0)]
    [InlineData("VID-20190501-120000.mp4", 2019, 5, 1, 12, 0, 0)]
    [InlineData("2011-03-15 napló.txt", 2011, 3, 15, 0, 0, 0)]
    [InlineData("Screenshot_2021-11-02-08-15-59.png", 2021, 11, 2, 8, 15, 59)]
    [InlineData("2014-07-18 10.30.00.jpg", 2014, 7, 18, 10, 30, 0)]
    [InlineData("/some/folder 19991231/20000101.jpg", 2000, 1, 1, 0, 0, 0)]
    [InlineData("Kartyak20150718.zip", 2015, 7, 18, 0, 0, 0)]
    public void Finds_a_date(string name, int y, int m, int d, int h, int min, int s) =>
        Assert.Equal(new DateTime(y, m, d, h, min, s), FileNameDate.TryParse(name));

    [Theory]
    [InlineData("DSCN3020.JPG")]              // a counter, not a date
    [InlineData("S3600018.JPG")]
    [InlineData("IMG_20141340_103000.jpg")]   // month 13
    [InlineData("20140230.jpg")]              // 30 February
    [InlineData("1234567890123.jpg")]         // a long number
    [InlineData("beolvasás0001.jpg")]
    public void Finds_nothing(string name) => Assert.Null(FileNameDate.TryParse(name));
}

public class MediaTypeTests
{
    [Theory]
    [InlineData("a.JPG", MediaType.Photo)]
    [InlineData("a.heic", MediaType.Photo)]
    [InlineData("a.3gp", MediaType.Video)]
    [InlineData("a.WAV", MediaType.Audio)]
    [InlineData("Cucmókok használati.odt", MediaType.Text)]
    [InlineData("alom.ico", MediaType.Other)]
    [InlineData("no-ending", MediaType.Other)]
    public void Judges_by_the_ending(string name, string expected) => Assert.Equal(expected, MediaType.FromFileName(name));
}
