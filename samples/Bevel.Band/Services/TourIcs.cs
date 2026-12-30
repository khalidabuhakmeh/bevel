using System.Text;
using Bevel.Band.Data;

namespace Bevel.Band.Services;

/// <summary>Builds a valid RFC 5545 .ics calendar feed from tour.csv.</summary>
public static class TourIcs
{
    // Fixed timestamp keeps exported .ics files deterministic across rebuilds.
    private const string CalendarStampUtc = "20261201T000000Z";

    public static string Build(ISiteData data)
    {
        var sb = new StringBuilder();
        sb.Append("BEGIN:VCALENDAR\r\n");
        sb.Append("VERSION:2.0\r\n");
        sb.Append("PRODID:-//Glass Harbor//Tour Dates//EN\r\n");
        sb.Append("CALSCALE:GREGORIAN\r\n");
        sb.Append($"X-WR-CALNAME:{Escape(data.Band.Name)} Tour Dates\r\n");

        foreach (var show in data.Tour)
        {
            var uid = $"{show.Date:yyyyMMdd}-{Slug(show.City)}@glassharbor.example";
            var start = show.Date.ToString("yyyyMMdd");
            var end = show.Date.AddDays(1).ToString("yyyyMMdd");
            sb.Append("BEGIN:VEVENT\r\n");
            sb.Append($"UID:{uid}\r\n");
            sb.Append($"DTSTAMP:{CalendarStampUtc}\r\n");
            sb.Append($"DTSTART;VALUE=DATE:{start}\r\n");
            sb.Append($"DTEND;VALUE=DATE:{end}\r\n");
            sb.Append($"SUMMARY:{Escape($"{data.Band.Name} at {show.Venue}")}\r\n");
            sb.Append($"LOCATION:{Escape($"{show.Venue}, {show.City}")}\r\n");
            sb.Append($"DESCRIPTION:{Escape($"Doors {show.DoorsTime} · With {show.Support} · {show.Status} ({show.PriceDisplay})")}\r\n");
            sb.Append($"URL:{show.TicketUrl}\r\n");
            sb.Append("END:VEVENT\r\n");
        }

        sb.Append("END:VCALENDAR\r\n");
        return sb.ToString();
    }

    private static string Escape(string value) =>
        value.Replace("\\", "\\\\").Replace(";", "\\;").Replace(",", "\\,").Replace("\n", "\\n");

    private static string Slug(string value) =>
        new(value.ToLowerInvariant().Where(c => char.IsLetterOrDigit(c) || c == '-').ToArray());
}
