using System.Globalization;
using System.Text.RegularExpressions;

namespace Siren.Components.Services;

/// <summary>
/// Reads the date a cookie ends the way browsers do (RFC 6265, section 5.1.1): the parts may come in any order.
/// </summary>
public static partial class CookieDate
{
    private static readonly string[] Months = ["jan", "feb", "mar", "apr", "may", "jun", "jul", "aug", "sep", "oct", "nov", "dec"];

    public static DateTime? Parse(string text)
    {
        TimeSpan? time = null;
        int? day = null, month = null, year = null;

        foreach (var token in Delimiters().Split(text))
        {
            if (time is null && Time().Match(token) is { Success: true } match)
            {
                var (hours, minutes, seconds) = (Number(match, 1), Number(match, 2), Number(match, 3));
                if (hours > 23 || minutes > 59 || seconds > 59)
                    return null;

                time = new TimeSpan(hours, minutes, seconds);
            }
            else if (day is null && Day().Match(token) is { Success: true } dayMatch)
                day = Number(dayMatch, 1);
            else if (month is null && token.Length >= 3 && Array.IndexOf(Months, token[..3].ToLowerInvariant()) is >= 0 and var index)
                month = index + 1;
            else if (year is null && Year().Match(token) is { Success: true } yearMatch)
                year = FullYear(Number(yearMatch, 1));
        }

        if (time is null || day is null || month is null || year is null or < 1601
            || day < 1 || day > DateTime.DaysInMonth(year.Value, month.Value))
            return null;

        return new DateTime(year.Value, month.Value, day.Value, 0, 0, 0, DateTimeKind.Utc).Add(time.Value).ToLocalTime();
    }

    private static int FullYear(int year) => year switch
    {
        <= 69 => year + 2000,
        <= 99 => year + 1900,
        _ => year,
    };

    private static int Number(Match match, int group) => int.Parse(match.Groups[group].ValueSpan, CultureInfo.InvariantCulture);

    [GeneratedRegex(@"[\t\x20-\x2F\x3B-\x40\x5B-\x60\x7B-\x7E]+")]
    private static partial Regex Delimiters();

    [GeneratedRegex("^([0-9]{1,2}):([0-9]{1,2}):([0-9]{1,2})(?![0-9])")]
    private static partial Regex Time();

    [GeneratedRegex("^([0-9]{1,2})(?![0-9])")]
    private static partial Regex Day();

    [GeneratedRegex("^([0-9]{2,4})(?![0-9])")]
    private static partial Regex Year();
}
