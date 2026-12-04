using System.Text.RegularExpressions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Bevel.StructuredData.Internal;

internal sealed partial class BevelStructuredDataOptionsValidator(IHostEnvironment? env = null) : IValidateOptions<BevelStructuredDataOptions>
{
    [GeneratedRegex(@"^[A-Za-z]{2,8}(-[A-Za-z0-9]{1,8})*$")]
    private static partial Regex LanguagePattern();

    public ValidateOptionsResult Validate(string? name, BevelStructuredDataOptions options)
    {
        var errors = new List<string>();
        void Url(string option, string? value)
        {
            if (value is not null && !IsSafeUrl(value))
                errors.Add(Diagnostics.Format(Diagnostics.InvalidUrl,
                    $"{option} '{Printable(value)}' must be an absolute http(s) URL or a site-relative path starting with a single '/'."));
        }

        Url(nameof(options.SiteUrl), options.SiteUrl);
        Url(nameof(options.OrganizationUrl), options.OrganizationUrl);
        Url(nameof(options.OrganizationLogo), options.OrganizationLogo);
        if (options.OrganizationSameAs is null)
            errors.Add(Diagnostics.Format(Diagnostics.InvalidUrl, "OrganizationSameAs cannot be null."));
        else
            foreach (var u in options.OrganizationSameAs) Url(nameof(options.OrganizationSameAs), u);

        if (options.Language is not null && !LanguagePattern().IsMatch(options.Language))
            errors.Add(Diagnostics.Format(Diagnostics.InvalidUrl,
                $"Language '{Printable(options.Language)}' must be a BCP 47 tag such as 'en' or 'en-US'."));

        if (ReportFiles.ResolveDirectory(env?.ContentRootPath ?? Directory.GetCurrentDirectory(), options.ReportDirectory) is null)
            errors.Add(Diagnostics.Format(Diagnostics.InvalidUrl,
                $"ReportDirectory '{Printable(options.ReportDirectory ?? "")}' must be a relative path that stays inside the content root (for example 'obj/bevel')."));

        return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
    }

    /// <summary>Absolute http(s) URL or a single-slash site-relative path; no backslashes, control chars or whitespace.</summary>
    internal static bool IsSafeUrl(string? value)
    {
        if (string.IsNullOrEmpty(value)) return false;
        foreach (var c in value)
            if (char.IsControl(c) || char.IsWhiteSpace(c) || c == '\\') return false;
        if (value[0] == '/') return value.Length == 1 || value[1] != '/';
        return Uri.TryCreate(value, UriKind.Absolute, out var uri)
               && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
               && !string.IsNullOrEmpty(uri.Host)
               && value.StartsWith(uri.Scheme + "://", StringComparison.OrdinalIgnoreCase);
    }

    private static string Printable(string v) => new(v.Select(static c => char.IsControl(c) ? '?' : c).Take(100).ToArray());
}
