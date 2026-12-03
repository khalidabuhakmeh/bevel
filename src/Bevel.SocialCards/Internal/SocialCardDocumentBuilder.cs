using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.RenderTree;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Bevel.SocialCards.Internal;

/// <summary>
///     Renders a card template and wraps it into the full standalone HTML document handed to the engine. The output is
///     deterministic (stable ordering, invariant culture, no timestamps) because the string is part of the cache key.
///     Document order: <c>@font-face</c> (bundled Inter, then <c>o.Fonts</c>) → <c>social-card.css</c> → style preset →
///     size variables → the snapshot's stylesheets (site → mapping → card) → the resolved <c>Background</c> variable (last, so it beats stylesheet defaults). The first two
///     groups are skipped when the template's <c>IncludeBaseStyles</c> is <c>false</c>. Stylesheets are inlined (one
///     <c>&lt;style data-card="…"&gt;</c> each); card text is only ever HTML-encoded markup in the body, never in a <c>&lt;style&gt;</c>.
/// </summary>
internal static partial class SocialCardDocumentBuilder
{
    public static async Task<string> BuildAsync(
        SocialCardData card,
        SocialCardOptionsSnapshot options,
        IReadOnlyList<SocialCardFont> fonts,
        ISocialCardAssetSource assets,
        IServiceProvider services,
        CancellationToken cancellationToken = default)
    {
        var templateType = options.TemplateType ?? typeof(DefaultSocialCard);
        var includeBase = SocialCardComponent.ReadIncludeBaseStyles(templateType);
        var body = await RenderTemplateAsync(templateType, card, options, services).ConfigureAwait(false);

        var css = new StringBuilder();

        // 1. fonts
        css.Append("@font-face{font-family:Inter;src:url(").Append(SocialCardPackageAssetUrls.InterFont)
            .Append(") format(\"woff2\");font-weight:100 900;font-style:normal}\n");
        foreach (var f in fonts)
        {
            css.Append("@font-face{font-family:\"").Append(SafeToken(f.Family, "font family")).Append("\";src:url(")
                .Append(SocialCardAssetUrls.ForFont(f)).Append(") format(\"").Append(FontFormat(f.Path)).Append('"').Append(')');
            if (f.Weight is { Length: > 0 } w) css.Append(";font-weight:").Append(SafeToken(w, "font weight"));
            if (f.Style is { Length: > 0 } st) css.Append(";font-style:").Append(SafeToken(st, "font style"));
            css.Append("}\n");
        }

        var html = new StringBuilder();
        html.Append("<!DOCTYPE html>\n<html dir=\"").Append(options.Dir).Append("\"><head><meta charset=\"utf-8\">\n");
        html.Append("<style data-card=\"fonts\">\n").Append(css).Append("</style>\n");

        // 2. package css + preset
        if (includeBase)
        {
            html.Append(await StyleTagAsync("package", SocialCardPackageAssetUrls.BaseCss, assets, cancellationToken).ConfigureAwait(false));
            if (!string.IsNullOrEmpty(options.Style))
            {
                if (!StyleNameRegex().IsMatch(options.Style))
                {
                    throw Invalid($"Style name '{options.Style}' is not valid (use lowercase letters, digits and '-').");
                }

                html.Append(await StyleTagAsync("style:" + options.Style, SocialCardPackageAssetUrls.StyleCss(options.Style), assets, cancellationToken).ConfigureAwait(false));
            }
        }

        // 3. size variables
        var vars = new StringBuilder(":root{--card-width:")
            .Append(options.Width.ToString(CultureInfo.InvariantCulture)).Append("px;--card-height:")
            .Append(options.Height.ToString(CultureInfo.InvariantCulture)).Append("px;");
        html.Append("<style data-card=\"vars\">").Append(vars).Append("}</style>\n");

        // 4. site → mapping → card stylesheets, in snapshot order
        for (var i = 0; i < options.Stylesheets.Count; i++)
        {
            var sheet = options.Stylesheets[i];
            var fromCard = options.StylesheetsFromCard is { } flags && i < flags.Count && flags[i];
            html.Append(await StyleTagAsync(sheet, SocialCardAssetUrls.ForAsset(sheet, fromCard), assets, cancellationToken).ConfigureAwait(false));
        }

        // 5. An explicit Background (card → mapping → site) wins over stylesheet defaults such as a copied base CSS that
        //    re-declares --card-bg-image: it is emitted last, on :root and .social-card, doubled for specificity (0,2,0) so
        //    a user rule on either selector cannot reset it. Nothing is emitted without a Background, so styles keep theirs.
        if (!string.IsNullOrWhiteSpace(options.Background))
        {
            html.Append("<style data-card=\"background\">:root:root,.social-card.social-card{--card-bg-image:url(")
                .Append(SocialCardPathPolicy.CssString(SocialCardAssetUrls.ForAsset(options.Background, options.BackgroundFromCard)))
                .Append(")}</style>\n");
        }

        html.Append("</head><body>").Append(body).Append("</body></html>\n");
        return html.ToString();
    }

    private static async Task<string> StyleTagAsync(string label, string url, ISocialCardAssetSource assets, CancellationToken ct)
    {
        var asset = await assets.TryGetAsync(url, ct).ConfigureAwait(false)
            ?? throw new BevelSocialCardException(Diagnostics.FileNotFound, $"Stylesheet '{label}' was not found (looked up as {url}).");
        var text = Encoding.UTF8.GetString(asset.Bytes).TrimStart('\uFEFF').Replace("\r\n", "\n", StringComparison.Ordinal);
        if (EndStyleRegex().IsMatch(text))
        {
            throw new BevelSocialCardException(Diagnostics.InvalidAssetPath,
                $"Stylesheet '{SocialCardPathPolicy.Describe(label)}' contains '</style', which could close the style element and inject markup. Remove it from the file.");
        }

        return $"<style data-card=\"{HtmlAttr(label)}\">\n{text}\n</style>\n";
    }

    private static async Task<string> RenderTemplateAsync(Type templateType, SocialCardData card, SocialCardOptionsSnapshot options, IServiceProvider services)
    {
        var context = new SocialCardContext(options.Layout, options.Dir);
        var loggerFactory = services.GetService<ILoggerFactory>() ?? NullLoggerFactory.Instance;
        try
        {
            await using var renderer = new HtmlRenderer(services, loggerFactory);
            return await renderer.Dispatcher.InvokeAsync(async () =>
            {
                RenderFragment fragment = b =>
                {
                    b.OpenComponent<CascadingValue<SocialCardContext>>(0);
                    b.AddComponentParameter(1, "Value", context);
                    b.AddComponentParameter(2, "ChildContent", (RenderFragment)(c =>
                    {
                        c.OpenComponent(0, templateType);
                        c.AddComponentParameter(1, nameof(SocialCardComponent.Card), card);
                        c.CloseComponent();
                    }));
                    b.CloseComponent();
                };
                var host = ParameterView.FromDictionary(new Dictionary<string, object?> { ["ChildContent"] = fragment });
                return (await renderer.RenderComponentAsync<FragmentHost>(host).ConfigureAwait(false)).ToHtmlString();
            }).ConfigureAwait(false);
        }
        catch (BevelSocialCardException)
        {
            throw;
        }
        catch (Exception ex)
        {
            var inner = ex is AggregateException { InnerExceptions.Count: 1 } ag ? ag.InnerException! : ex;
            if (inner is BevelSocialCardException be) throw be;
            throw new BevelSocialCardException(Diagnostics.RenderFailure,
                $"Template {templateType.Name} failed to render: {inner.Message}", inner);
        }
    }

    private sealed class FragmentHost : ComponentBase
    {
        [Parameter] public RenderFragment? ChildContent { get; set; }

        protected override void BuildRenderTree(Microsoft.AspNetCore.Components.Rendering.RenderTreeBuilder builder) =>
            builder.AddContent(0, ChildContent);
    }

    private static string FontFormat(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".woff2" => "woff2",
        ".woff" => "woff",
        ".otf" => "opentype",
        _ => "truetype",
    };

    private static string SafeToken(string value, string what) =>
        TokenRegex().IsMatch(value) ? value : throw Invalid($"The {what} '{value}' contains characters that are not allowed (quotes, braces, semicolons, angle brackets or backslashes).");

    private static string HtmlAttr(string s) => System.Net.WebUtility.HtmlEncode(s);

    private static BevelSocialCardException Invalid(string message) => new(Diagnostics.InvalidOptions, message);

    [GeneratedRegex(@"^[\p{L}\p{N} ._\-%]+$")]
    private static partial Regex TokenRegex();

    [GeneratedRegex("^[a-z0-9][a-z0-9-]*$")]
    private static partial Regex StyleNameRegex();

    [GeneratedRegex("</style", RegexOptions.IgnoreCase)]
    private static partial Regex EndStyleRegex();
}
