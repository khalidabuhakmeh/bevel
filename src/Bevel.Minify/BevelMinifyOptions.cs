using NUglify.Css;
using NUglify.Html;
using NUglify.JavaScript;

namespace Bevel.Minify;

/// <summary>Options for <c>AddBevelMinify</c>.</summary>
public sealed class BevelMinifyOptions
{
    /// <summary>Minify HTML. Default <c>true</c>.</summary>
    public bool Html { get; set; } = true;

    /// <summary>Minify CSS. Default <c>true</c>.</summary>
    public bool Css { get; set; } = true;

    /// <summary>Minify JavaScript. Default <c>true</c>.</summary>
    public bool JavaScript { get; set; } = true;

    /// <summary>Also minify in the Development environment (outside an export). Default <c>false</c>.</summary>
    public bool MinifyInDevelopment { get; set; }

    /// <summary>Minify copied <c>.css</c>, <c>.js</c>, <c>.mjs</c>, <c>.html</c> and <c>.htm</c> assets on export. Default <c>true</c>.</summary>
    public bool MinifyAssetsOnExport { get; set; } = true;

    /// <summary>What to do when minification fails. Default <see cref="BevelMinifyErrorPolicy.Warn" />.</summary>
    public BevelMinifyErrorPolicy OnError { get; set; } = BevelMinifyErrorPolicy.Warn;

    /// <summary>
    ///     Globs (relative to the asset source, case-insensitive) of files that are served or copied unchanged.
    ///     Default: <c>**/*.min.css</c>, <c>**/*.min.js</c>, <c>**/*.min.mjs</c>.
    /// </summary>
    public IList<string> Exclude { get; set; } = ["**/*.min.css", "**/*.min.js", "**/*.min.mjs"];

    /// <summary>Adjusts the HTML settings used for every call (applied to a fresh instance each time).</summary>
    public Action<HtmlSettings>? ConfigureHtml { get; set; }

    /// <summary>Adjusts the CSS settings used for every call (applied to a fresh instance each time).</summary>
    public Action<CssSettings>? ConfigureCss { get; set; }

    /// <summary>Adjusts the JavaScript settings used for every call (applied to a fresh instance each time).</summary>
    public Action<CodeSettings>? ConfigureJavaScript { get; set; }

    /// <summary>Inputs larger than this many UTF-8 bytes pass through unchanged. Default 10 MB.</summary>
    public long MaxInputBytes { get; set; } = 10 * 1024 * 1024;
}
