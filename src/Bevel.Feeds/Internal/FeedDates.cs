using System.Globalization;

namespace Bevel.Feeds.Internal;

internal static class FeedDates
{
    /// <summary>RFC 822 date in UTC, for example <c>Mon, 02 Jan 2006 15:04:05 GMT</c>.</summary>
    public static string Rfc822(DateTimeOffset value)
    {
        return value.ToUniversalTime().ToString("r", CultureInfo.InvariantCulture);
    }

    /// <summary>RFC 3339 date in UTC without sub-seconds, for example <c>2006-01-02T15:04:05Z</c>.</summary>
    public static string Rfc3339(DateTimeOffset value)
    {
        return value.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
    }

    /// <summary>UTC and truncated to whole seconds, so values compare and format the same everywhere.</summary>
    public static DateTimeOffset Normalize(DateTimeOffset value)
    {
        var utc = value.ToUniversalTime();
        return new DateTimeOffset(utc.Ticks - utc.Ticks % TimeSpan.TicksPerSecond, TimeSpan.Zero);
    }
}
