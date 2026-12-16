using NUglify.Css;
using NUglify.Html;
using NUglify.JavaScript;

namespace Bevel.Minify;

/// <summary>Per-route options for <c>MapMinifiedFile</c>, <c>MapMinifiedCss</c>, <c>MapMinifiedJs</c> and <c>MapMinifiedAssets</c>.</summary>
public sealed class BevelMinifyFileOptions
{
    /// <summary>
    ///     <c>true</c> forces minification (even in Development or for files matching <c>Exclude</c>), <c>false</c> serves the
    ///     source unchanged, <c>null</c> (default) follows <see cref="BevelMinifyOptions" />.
    /// </summary>
    public bool? Minify { get; set; }

    /// <summary>Overrides NUglify CSS settings for this route.</summary>
    public Action<CssSettings>? ConfigureCss { get; set; }

    /// <summary>Overrides NUglify JavaScript settings for this route.</summary>
    public Action<CodeSettings>? ConfigureJavaScript { get; set; }

    /// <summary>Overrides NUglify HTML settings for this route.</summary>
    public Action<HtmlSettings>? ConfigureHtml { get; set; }
}
