using System.Text;
using Bevel.Conference.Data;

namespace Bevel.Conference;

/// <summary>Builds an iCalendar (.ics) feed. The format is plain text with a few strict rules.</summary>
public static class CalendarFeed
{
    // iCalendar lines end in CRLF, not just LF.
    private const string NewLine = "\r\n";

    // #region ics-build
    public static string Build(SiteConfig site, IEnumerable<Session> sessions, ISiteLinks links)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(site.TimeZone);
        var lines = new List<string>
        {
            "BEGIN:VCALENDAR",
            "VERSION:2.0",
            "PRODID:-//Bevel Conf//Schedule//EN",
            "CALSCALE:GREGORIAN",
            "X-WR-CALNAME:" + Escape(site.Title)
        };

        foreach (var session in sessions)
        {
            // Sessions are written in local conference time. Calendars want UTC.
            var start = TimeZoneInfo.ConvertTimeToUtc(session.Start, zone);
            var end = TimeZoneInfo.ConvertTimeToUtc(session.End, zone);

            lines.Add("BEGIN:VEVENT");
            lines.Add($"UID:{session.Slug}@bevel-conf.example");
            // DTSTAMP says when the event was written. A fixed value keeps the file identical between builds.
            lines.Add("DTSTAMP:20261129T000000Z");
            lines.Add($"DTSTART:{start:yyyyMMdd'T'HHmmss'Z'}");
            lines.Add($"DTEND:{end:yyyyMMdd'T'HHmmss'Z'}");
            lines.Add("SUMMARY:" + Escape(session.Title));
            lines.Add("DESCRIPTION:" + Escape($"{session.Summary} Speaker: {session.Speaker.Name}."));
            lines.Add("LOCATION:" + Escape($"{session.Room}, {site.City}"));
            // links.To(...) respects PathBase. AbsoluteUrl adds the SiteUrl origin, so the URL is right wherever the site is hosted.
            lines.Add("URL:" + links.AbsoluteUrl(links.To(session)));
            lines.Add("END:VEVENT");
        }

        lines.Add("END:VCALENDAR");
        return string.Concat(lines.Select(line => Fold(line) + NewLine));
    }
    // #endregion ics-build

    // #region ics-escape
    /// <summary>Escapes the characters that have a meaning inside an iCalendar text value.</summary>
    private static string Escape(string text) => text
        .Replace("\\", "\\\\")
        .Replace(";", "\\;")
        .Replace(",", "\\,")
        .Replace("\r\n", "\\n")
        .Replace("\n", "\\n");
    // #endregion ics-escape

    // #region ics-fold
    /// <summary>
    ///     Lines may be at most 75 bytes. A longer line continues on the next line, which starts with one space.
    ///     Counting bytes (not characters) keeps multi-byte letters like "ã" whole.
    /// </summary>
    private static string Fold(string line)
    {
        var result = new StringBuilder();
        var bytesInLine = 0;

        foreach (var rune in line.EnumerateRunes())
        {
            var size = rune.Utf8SequenceLength;
            if (bytesInLine + size > 75)
            {
                result.Append(NewLine).Append(' ');
                bytesInLine = 1; // the leading space counts
            }

            result.Append(rune.ToString());
            bytesInLine += size;
        }

        return result.ToString();
    }
    // #endregion ics-fold
}
