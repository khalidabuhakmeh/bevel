using System.Text;
using Bevel.Resume.Data;

namespace Bevel.Resume.Services;

/// <summary>Builds a vCard 3.0 (.vcf) download from the YAML profile.</summary>
public static class VCardBuilder
{
    public static string Build(Profile profile)
    {
        var parts = profile.Name.Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
        var first = parts.Length > 0 ? parts[0] : profile.Name;
        var last = parts.Length > 1 ? parts[1] : "";

        var sb = new StringBuilder();
        sb.Append("BEGIN:VCARD\r\n");
        sb.Append("VERSION:3.0\r\n");
        sb.Append("N:").Append(Escape(last)).Append(';').Append(Escape(first)).Append(";;;\r\n");
        sb.Append("FN:").Append(Escape(profile.Name)).Append("\r\n");
        sb.Append("TITLE:").Append(Escape(profile.Role)).Append("\r\n");
        sb.Append("ADR;TYPE=WORK:;;").Append(Escape(profile.Location)).Append(";;;;\r\n");
        sb.Append("EMAIL;TYPE=INTERNET:").Append(Escape(profile.Email)).Append("\r\n");
        sb.Append("URL:").Append(Escape(profile.Website)).Append("\r\n");
        sb.Append("NOTE:").Append(Escape(profile.Summary)).Append("\r\n");
        sb.Append("END:VCARD\r\n");
        return sb.ToString();
    }

    private static string Escape(string value) =>
        value
            .Replace("\\", "\\\\")
            .Replace("\r\n", "\\n")
            .Replace("\n", "\\n")
            .Replace(";", "\\;")
            .Replace(",", "\\,");
}
