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

    /// <summary>Overrides the <c>sizes</c> attribute (default from options, <c>100vw</c>).</summary>
    [Parameter] public string? Sizes { get; set; }

    /// <summary>Above-the-fold image: <c>loading="eager"</c> and <c>fetchpriority="high"</c>.</summary>
    [Parameter] public bool Priority { get; set; }

    /// <summary>CSS class on the <c>&lt;img&gt;</c>.</summary>
    [Parameter] public string? Class { get; set; }

    /// <summary>Extra attributes, splatted on the <c>&lt;img&gt;</c>.</summary>
    [Parameter(CaptureUnmatchedValues = true)] public Dictionary<string, object>? AdditionalAttributes { get; set; }

    [Inject] private IBevelImages Images { get; set; } = null!;

    /// <inheritdoc />
    protected override async Task OnParametersSetAsync()
    {
        var p = await Images.PrepareAsync(new BevelImageRequest(Src)
        {
            Widths = Widths,
            Quality = Quality,
            Lossless = Lossless,
            Sizes = Sizes,
            OnUnresolved = BevelImageFailureMode.Throw,
        });
        var extra = AdditionalAttributes?.Select(static kv => new KeyValuePair<string, object?>(kv.Key, kv.Value));
        _html = ImageMarkupWriter.Write(p, Alt, extra, Priority ? "eager" : "lazy", Priority ? "high" : null, Class);
    }
}
