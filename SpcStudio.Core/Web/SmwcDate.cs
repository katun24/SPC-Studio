using System.Globalization;

namespace SpcStudio.Web;

// A moment SMWCentral's API writes in seconds since 1970, written as the day it falls on in UTC.
public static class SmwcDate
{
    private const string DayFormat = "yyyy-MM-dd";

    // The day a moment falls on, as year, month and day.
    public static string DayTextOf(long unixSeconds)
    {
        return DateTimeOffset.FromUnixTimeSeconds(unixSeconds).ToString(DayFormat, CultureInfo.InvariantCulture);
    }
}
