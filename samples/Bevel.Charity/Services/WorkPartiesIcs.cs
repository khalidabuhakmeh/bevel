using System.Text;
using Bevel.Charity.Data;

namespace Bevel.Charity.Services;

/// <summary>Builds a valid RFC 5545 .ics calendar feed from workparties.csv.</summary>
public static class WorkPartiesIcs
{
    // Fixed timestamp keeps exported .ics files deterministic across rebuilds.
    private const string CalendarStampUtc = "20261201T000000Z";

    public static string Build(ISiteData data)
    {
        var sb = new StringBuilder();
        sb.Append("BEGIN:VCALENDAR\r\n");
        sb.Append("VERSION:2.0\r\n");
        sb.Append("PRODID:-//Cascadia Watershed Trust//Volunteer Work Parties//EN\r\n");
        sb.Append("CALSCALE:GREGORIAN\r\n");
        sb.Append($"X-WR-CALNAME:{Escape(data.Org.Name)} Work Parties\r\n");

        foreach (var workParty in data.WorkParties)
        {
            var date = DateOnly.Parse(workParty.DateIso);
            var start = TimeOnly.Parse(workParty.StartTime);
            var end = TimeOnly.Parse(workParty.EndTime);
            sb.Append("BEGIN:VEVENT\r\n");
            sb.Append($"UID:{workParty.Slug}-{date:yyyyMMdd}@cascadia-trust.example\r\n");
            sb.Append($"DTSTAMP:{CalendarStampUtc}\r\n");
            sb.Append($"DTSTART:{date.ToDateTime(start):yyyyMMdd'T'HHmmss}\r\n");
            sb.Append($"DTEND:{date.ToDateTime(end):yyyyMMdd'T'HHmmss}\r\n");
            sb.Append($"SUMMARY:{Escape(workParty.Title)}\r\n");
            sb.Append($"LOCATION:{Escape(workParty.MeetingPoint)}\r\n");
            sb.Append($"DESCRIPTION:{Escape($"{workParty.Watershed}. {workParty.BringNote}")}\r\n");
            sb.Append("END:VEVENT\r\n");
        }

        sb.Append("END:VCALENDAR\r\n");
        return sb.ToString();
    }

    private static string Escape(string value) =>
        value.Replace("\\", "\\\\").Replace(";", "\\;").Replace(",", "\\,").Replace("\n", "\\n");
}
