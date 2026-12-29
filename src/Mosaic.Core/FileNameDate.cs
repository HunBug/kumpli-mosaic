using System.Globalization;
using System.Text.RegularExpressions;

namespace Mosaic.Core;

/// <summary>
/// Finds a date in a file name. Only patterns that cannot easily be something else: a full date with a
/// four-digit year between 1990 and 2100, optionally followed by a time.
/// </summary>
public static partial class FileNameDate
{
    // 20140718_103000, 20140718-103000, 20140718103000, 2014-07-18 10.30.00, 2014_07_18, 20140718 ...
    [GeneratedRegex(@"(?<!\d)(?<y>(19|20)\d\d)[-_.]?(?<m>[01]\d)[-_.]?(?<d>[0-3]\d)(?:[-_ T.]?(?<H>[0-2]\d)[-_.:]?(?<M>[0-5]\d)[-_.:]?(?<S>[0-5]\d))?(?!\d)")]
    private static partial Regex Pattern();

    public static DateTime? TryParse(string fileName)
    {
        var name = Path.GetFileNameWithoutExtension(fileName);
        foreach (Match match in Pattern().Matches(name))
        {
            int Part(string group) => match.Groups[group].Success
                ? int.Parse(match.Groups[group].ValueSpan, CultureInfo.InvariantCulture) : 0;
            int year = Part("y"), month = Part("m"), day = Part("d");
            if (year is < 1990 or > 2100 || month is < 1 or > 12 || day < 1 || day > DateTime.DaysInMonth(year, month))
                continue;
            int hour = Part("H"), minute = Part("M"), second = Part("S");
            if (hour > 23) continue;
            // No time zone is known for a file name: the value is local time as the device showed it.
            return new DateTime(year, month, day, hour, minute, second, DateTimeKind.Unspecified);
        }
        return null;
    }
}
