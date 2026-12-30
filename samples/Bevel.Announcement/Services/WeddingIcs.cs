using System.Text;
using Bevel.Announcement.Data;

namespace Bevel.Announcement.Services;

/// <summary>Builds a valid RFC 5545 .ics invite covering the wedding weekend schedule.</summary>
public static class WeddingIcs
{
    // Fixed timestamp keeps exported .ics files deterministic across rebuilds.
    private const string CalendarStampUtc = "20261201T000000Z";

    public static string Build(ISiteData data)
    {
        var wedding = data.Wedding;
        var sb = new StringBuilder();
        sb.Append("BEGIN:VCALENDAR\r\n");
        sb.Append("VERSION:2.0\r\n");
        sb.Append("PRODID:-//Clara and Mateo//Wedding Weekend//EN\r\n");
        sb.Append("CALSCALE:GREGORIAN\r\n");
        sb.Append($"X-WR-CALNAME:{Escape(wedding.CoupleShort)} Wedding Weekend\r\n");

        foreach (var item in data.Schedule)
        {
            var date = DateOnly.Parse(item.DateIso);
            var start = TimeOnly.Parse(item.Time);
            var end = start.AddHours(item.Order == 5 ? 4 : 2);
            var dtStart = date.ToDateTime(start).ToString("yyyyMMdd'T'HHmmss");
            var dtEnd = date.ToDateTime(end).ToString("yyyyMMdd'T'HHmmss");
            sb.Append("BEGIN:VEVENT\r\n");
            sb.Append($"UID:cm-{item.Order}-{date:yyyyMMdd}@clara-and-mateo.example\r\n");
            sb.Append($"DTSTAMP:{CalendarStampUtc}\r\n");
            sb.Append($"DTSTART:{dtStart}\r\n");
            sb.Append($"DTEND:{dtEnd}\r\n");
            sb.Append($"SUMMARY:{Escape($"{wedding.CoupleShort}: {item.Title}")}\r\n");
            sb.Append($"LOCATION:{Escape($"{item.Location}, {wedding.CityState}")}\r\n");
            sb.Append($"DESCRIPTION:{Escape($"{item.Attire}. {item.Notes}")}\r\n");
            sb.Append("END:VEVENT\r\n");
        }

        sb.Append("END:VCALENDAR\r\n");
        return sb.ToString();
    }

    private static string Escape(string value) =>
        value.Replace("\\", "\\\\").Replace(";", "\\;").Replace(",", "\\,").Replace("\n", "\\n");
}
