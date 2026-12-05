using Bevel.Images.Internal;
using Microsoft.AspNetCore.Components;

namespace Bevel.Images;

/// <summary>
///     Renders a responsive <c>&lt;picture&gt;</c> with WebP variants of a site image. Variants are encoded through the
///     content-hash cache while rendering, so <c>srcset</c> lists only files that exist. The original is always the
///     <c>&lt;img&gt;</c> fallback. SVG, animated, already-WebP and skipped images render a plain <c>&lt;img&gt;</c>.
/// </summary>
public partial class BevelImage : ComponentBase
{
    private readonly List<(string Url, int Width)> _variants = [];
    private string _fallbackSrc = "";
    private string? _fetchPriority;
    private int? _height;
    private string _loading = "lazy";
    private string _sizes = "100vw";
    private string _srcset = "";
    private int? _width;

    /// <summary>Site-relative source such as <c>/images/hero.jpg</c> (a wwwroot or asset folder file). Required.</summary>
    [Parameter, EditorRequired] public string Src { get; set; } = "";

    /// <summary>Alternative text. Required; use an empty string for decorative images.</summary>
    [Parameter, EditorRequired] public string Alt { get; set; } = "";

    /// <summary>Overrides the configured candidate widths (and any matching rule) for this image.</summary>
    [Parameter] public IReadOnlyList<int>? Widths { get; set; }

    /// <summary>Overrides the WebP quality (1-100).</summary>
    [Parameter] public int? Quality { get; set; }

    /// <summary>Overrides lossless encoding.</summary>
    [Parameter] public bool? Lossless { get; set; }

    /// <summary>Overrides the <c>sizes</c> attribute (default from options, <c>100vw</c>).</summary>
    [Parameter] public string? Sizes { get; set; }

    /// <summary>Above-the-fold image: <c>loading="eager"</c> and <c>fetchpriority="high"</c>.</summary>
    [Parameter] public bool Priority { get; set; }

    /// <summary>CSS class on the <c>&lt;img&gt;</c>.</summary>
    [Parameter] public string? Class { get; set; }

    /// <summary>Extra attributes, splatted on the <c>&lt;img&gt;</c>.</summary>
    [Parameter(CaptureUnmatchedValues = true)] public Dictionary<string, object>? AdditionalAttributes { get; set; }

    [Inject] private ResponsiveImagePreparer Preparer { get; set; } = null!;

    /// <inheritdoc />
    protected override async Task OnParametersSetAsync()
    {
        _loading = Priority ? "eager" : "lazy";
        _fetchPriority = Priority ? "high" : null;

        var p = await Preparer.PrepareAsync(new PrepareRequest(Src, Widths, Quality, Lossless, Sizes,
            Markdown: false, Unresolved: UnresolvedPolicy.ThrowOnExport));
        _fallbackSrc = p.FallbackSrc;
        _width = p.Width;
        _height = p.Height;
        _sizes = p.Sizes;
        _srcset = p.SrcSet;
        _variants.Clear();
        _variants.AddRange(p.Variants.Select(static v => (v.Url, v.Width)));
    }
}
