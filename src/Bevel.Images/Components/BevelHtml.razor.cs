using Microsoft.AspNetCore.Components;

namespace Bevel.Images;

/// <summary>
///     Renders <see cref="Html" /> after rewriting its <c>&lt;img data-bevel-image&gt;</c> markers into optimized markup
///     (<see cref="IBevelImages.RewriteHtmlAsync" />). Use it for HTML produced by custom Markdig extensions or built by hand.
///     <b>The HTML is written unencoded</b>: only pass markup you trust, as with any <see cref="MarkupString" />.
/// </summary>
public partial class BevelHtml : ComponentBase
{
    private string _html = "";

    /// <summary>The HTML to render. Unmarked content is written exactly as given.</summary>
    [Parameter, EditorRequired] public string Html { get; set; } = "";

    /// <summary>Default <c>sizes</c> for markers without <c>data-bevel-sizes</c>.</summary>
    [Parameter] public string? Sizes { get; set; }

    /// <summary>Default light and dark pair mode for markers without <c>data-bevel-theme</c>.</summary>
    [Parameter] public BevelImageTheme Theme { get; set; } = BevelImageTheme.Media;

    [Inject] private IBevelImages Images { get; set; } = null!;

    /// <inheritdoc />
    protected override async Task OnParametersSetAsync() =>
        _html = await Images.RewriteHtmlAsync(Html ?? "", new BevelHtmlRewriteOptions { Sizes = Sizes, Theme = Theme });
}
