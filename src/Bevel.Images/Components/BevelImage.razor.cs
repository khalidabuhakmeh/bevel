using Bevel.Images.Internal;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;

namespace Bevel.Images;

/// <summary>
///     Renders a responsive <c>&lt;picture&gt;</c> with WebP (and, opt-in, AVIF) variants of a site image. Variants are encoded through the
///     content-hash cache while rendering, so <c>srcset</c> lists only files that exist. The original is always the
///     <c>&lt;img&gt;</c> fallback. SVG, animated, already-WebP and skipped images render a plain <c>&lt;img&gt;</c>.
/// </summary>
public partial class BevelImage : ComponentBase
{
    private string _html = "";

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

    /// <summary>Overrides whether AVIF variants are also encoded and listed before WebP (default from options, off).</summary>
    [Parameter] public bool? Avif { get; set; }

    /// <summary>Overrides the AVIF quality (1-100).</summary>
    [Parameter] public int? AvifQuality { get; set; }

    /// <summary>Overrides the <c>sizes</c> attribute (default from options, <c>100vw</c>).</summary>
    [Parameter] public string? Sizes { get; set; }

    /// <summary>
    ///     Dark variant of the image. Prepared with the same settings and written in the structure chosen by <see cref="Theme" />. A dark
    ///     image that cannot be optimized is still rendered (as a plain image), never dropped. Pair images of the same aspect ratio to
    ///     avoid layout shift.
    /// </summary>
    [Parameter] public string? DarkSrc { get; set; }

    /// <summary>
    ///     How a <see cref="DarkSrc" /> pair is written. <see cref="BevelImageTheme.Media" /> (default) needs no CSS but follows only the
    ///     OS setting; <see cref="BevelImageTheme.Attribute" /> writes two <c>&lt;picture data-bevel-theme&gt;</c> elements for your CSS to
    ///     switch (supports a manual theme toggle). Avoid <see cref="Priority" /> with <c>Attribute</c>.
    /// </summary>
    [Parameter] public BevelImageTheme Theme { get; set; } = BevelImageTheme.Media;

    /// <summary>Above-the-fold image: <c>loading="eager"</c> and <c>fetchpriority="high"</c>.</summary>
    [Parameter] public bool Priority { get; set; }

    /// <summary>CSS class on the <c>&lt;img&gt;</c>.</summary>
    [Parameter] public string? Class { get; set; }

    /// <summary>Extra attributes, splatted on the <c>&lt;img&gt;</c>.</summary>
    [Parameter(CaptureUnmatchedValues = true)] public Dictionary<string, object>? AdditionalAttributes { get; set; }

    [Inject] private IBevelImages Images { get; set; } = null!;

    [Inject] private ILoggerFactory LoggerFactory { get; set; } = null!;

    /// <inheritdoc />
    protected override async Task OnParametersSetAsync()
    {
        var p = await Images.PrepareAsync(new BevelImageRequest(Src)
        {
            Widths = Widths,
            Quality = Quality,
            Lossless = Lossless,
            Avif = Avif,
            AvifQuality = AvifQuality,
            Sizes = Sizes,
            DarkSrc = DarkSrc,
            OnUnresolved = BevelImageFailureMode.Throw,
        });
        if (Theme == BevelImageTheme.Media && ImageMarkupWriter.RatiosDiffer(p))
            LoggerFactory.CreateLogger<BevelImage>().LogDebug(
                "BevelImage {Src} and its dark image {Dark} have different aspect ratios ({W}x{H} vs {DW}x{DH}); the layout shifts when the color scheme changes.",
                p.Src, p.Dark!.Src, p.Width, p.Height, p.Dark.Width, p.Dark.Height);
        var extra = AdditionalAttributes?.Select(static kv => new KeyValuePair<string, object?>(kv.Key, kv.Value));
        _html = ImageMarkupWriter.Write(p, Alt, extra, Priority ? "eager" : "lazy", Priority ? "high" : null, Class, Theme);
    }
}
