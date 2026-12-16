using NUglify.Css;
using NUglify.Html;
using NUglify.JavaScript;

namespace Bevel.Minify;

/// <summary>Minifies CSS, JavaScript and HTML text with NUglify.</summary>
public interface IBevelMinifier
{
    /// <summary>Minifies <paramref name="input" /> using the configured options.</summary>
    /// <param name="input">The source text.</param>
    /// <param name="format">The format of <paramref name="input" />.</param>
    /// <param name="sourceName">A name used in diagnostics, such as a path.</param>
    BevelMinifyResult Minify(string input, BevelMinifyFormat format, string? sourceName = null);

    /// <summary>
    ///     Minifies with per-call overrides applied to fresh settings after the global
    ///     <see cref="BevelMinifyOptions" /> configuration.
    /// </summary>
    /// <param name="input">The source text.</param>
    /// <param name="format">The format of <paramref name="input" />.</param>
    /// <param name="sourceName">A name used in diagnostics, such as a path.</param>
    /// <param name="overrideHtml">Optional HTML settings override.</param>
    /// <param name="overrideCss">Optional CSS settings override.</param>
    /// <param name="overrideJavaScript">Optional JavaScript settings override.</param>
    BevelMinifyResult Minify(string input, BevelMinifyFormat format, string? sourceName,
        Action<HtmlSettings>? overrideHtml, Action<CssSettings>? overrideCss, Action<CodeSettings>? overrideJavaScript);
}
