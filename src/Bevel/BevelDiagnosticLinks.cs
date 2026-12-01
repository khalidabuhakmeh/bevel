using System.Text.RegularExpressions;

namespace Bevel;

/// <summary>
///     Help links for <c>BEVELnnn</c> diagnostics. The URL goes at the very end of a message
///     (<c>… Help: https://…/bevel012/</c>), so MSBuild-format lines (<c>file(line,col): error BEVEL012: message</c>)
///     stay parseable: the code, location and severity come first.
/// </summary>
internal static partial class DiagnosticLinks
{
    /// <summary>Base URL of the diagnostics reference pages.</summary>
    public const string BaseUrl = "https://khalidabuhakmeh.github.io/bevel/reference/diagnostics/";

    [GeneratedRegex(@"^BEVEL\d{3}$", RegexOptions.CultureInvariant)]
    private static partial Regex Code();

    /// <summary>True for Bevel's own codes (<c>BEVEL</c> and three digits); processor-defined codes have no page.</summary>
    public static bool IsBevelCode(string? id)
    {
        return id is not null && Code().IsMatch(id);
    }

    /// <summary>The help URL for <paramref name="id" /> (<c>BEVEL012</c> → <c>…/bevel012/</c>), or <c>null</c> when it is not a Bevel code.</summary>
    public static string? For(string? id)
    {
        return IsBevelCode(id) ? BaseUrl + id!.ToLowerInvariant() + "/" : null;
    }

    /// <summary>
    ///     <paramref name="message" /> followed by <c>Help: &lt;url&gt;</c> for a Bevel code. Idempotent; other codes are
    ///     returned unchanged.
    /// </summary>
    public static string Append(string message, string? id)
    {
        var url = For(id);
        if (url is null || message.Contains(url, StringComparison.Ordinal)) return message;
        // A wrapped inner message (e.g. from a package) may already carry its own link; do not add a second one.
        if (message.Contains("Help: ", StringComparison.Ordinal)) return message;
        return message.TrimEnd() + " Help: " + url;
    }
}
