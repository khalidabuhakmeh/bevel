namespace Bevel.Minify.Internal;

/// <summary>Diagnostic codes BEVEL143–BEVEL147 and message formatting.</summary>
internal static class Diagnostics
{
    /// <summary>CSS minification failed (warning under <c>Warn</c>, error under <c>Fail</c>).</summary>
    public const string CssFailed = "BEVEL143";

    /// <summary>JavaScript minification failed (warning under <c>Warn</c>, error under <c>Fail</c>).</summary>
    public const string JavaScriptFailed = "BEVEL144";

    /// <summary>HTML minification failed (warning under <c>Warn</c>, error under <c>Fail</c>).</summary>
    public const string HtmlFailed = "BEVEL145";

    /// <summary>A mapped minified asset would overwrite its own source in <c>wwwroot</c> (error).</summary>
    public const string SelfOverwrite = "BEVEL146";

    /// <summary>Unsupported or unknown file extension for a minified mapping (error).</summary>
    public const string UnsupportedExtension = "BEVEL147";

    /// <summary>The code for a minification failure of the given format.</summary>
    public static string CodeFor(BevelMinifyFormat format) => format switch
    {
        BevelMinifyFormat.Css => CssFailed,
        BevelMinifyFormat.JavaScript => JavaScriptFailed,
        _ => HtmlFailed
    };

    /// <summary>The help URL for a code.</summary>
    public static string HelpUrl(string code) => DiagnosticLinks.BaseUrl + code.ToLowerInvariant() + "/";

    /// <summary><c>severity CODE: message Help: url</c>.</summary>
    public static string Format(string severity, string code, string message) =>
        DiagnosticLinks.Append($"{severity} {code}: {message}", code);
}
