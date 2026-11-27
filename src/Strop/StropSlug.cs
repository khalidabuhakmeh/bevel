using System.Globalization;
using System.Text;

namespace Strop;

/// <summary>
/// Helper utilities for generating clean URL slugs and valid C# identifiers.
/// </summary>
public static class StropSlug
{
    /// <summary>Converts text to a lowercase, URL-safe slug.</summary>
    public static string Slugify(string input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return "item";
        }

        var normalized = input.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(normalized.Length);
        var prevDash = false;

        foreach (var ch in normalized)
        {
            var category = CharUnicodeInfo.GetUnicodeCategory(ch);
            if (category == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            if (char.IsAsciiLetterOrDigit(ch))
            {
                sb.Append(char.ToLowerInvariant(ch));
                prevDash = false;
            }
            else if (!prevDash && sb.Length > 0)
            {
                sb.Append('-');
                prevDash = true;
            }
        }

        var result = sb.ToString().Trim('-');
        return result.Length > 0 ? result : "item";
    }
}
