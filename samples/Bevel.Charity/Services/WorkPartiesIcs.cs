using System.Text;
using Bevel.Charity.Data;

namespace Bevel.Charity.Services;

public static class WorkPartiesIcs
{
    public static string Build(ISiteData data)
    {
        var sb = new StringBuilder();
        sb.Append("BEGIN:VCALENDAR\r\n");
        sb.Append("VERSION:2.0\r\n");
        sb.Append("PRODID:-//Cascadia Watershed Trust//Volunteer Work Parties//EN\r\n");
        sb.Append("CALSCALE:GREGORIAN\r\n");
        sb.Append($"X-WR-CALNAME:{Escape(data.Org.Name)} Work Parties\r\n");

        foreach (var wp in data.WorkParties)
        {
            var date = DateOnly.Parse(wp.DateIso);
            var start = TimeOnly.Parse(wp.StartTime);
            var end = TimeOnly.Parse(wp.EndTime);
            sb.Append("BEGIN:VEVENT\r\n");
            sb.Append($"UID:{wp.Slug}-{date:yyyyMMdd}@cascadia-trust.example\r\n");
            sb.Append("DTSTAMP:20261201T000000Z\r\n");
            sb.Append($"DTSTART:{date.ToDateTime(start):yyyyMMdd'T'HHmmss}\r\n");
            sb.Append($"DTEND:{date.ToDateTime(end):yyyyMMdd'T'HHmmss}\r\n");
            sb.Append($"SUMMARY:{Escape(wp.Title)}\r\n");
            sb.Append($"LOCATION:{Escape(wp.MeetingPoint)}\r\n");
            sb.Append($"DESCRIPTION:{Escape($"{wp.Watershed}. {wp.BringNote}")}\r\n");
            sb.Append("END:VEVENT\r\n");
        }

        sb.Append("END:VCALENDAR\r\n");
        return sb.ToString();
    }

    private static string Escape(string value) =>
        value.Replace("\\", "\\\\").Replace(";", "\\;").Replace(",", "\\,").Replace("\n", "\\n");
}
