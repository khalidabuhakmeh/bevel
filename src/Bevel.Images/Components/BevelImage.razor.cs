using System.Globalization;
using Bevel.Images.Internal;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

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

    [Inject] private ISiteLinks Links { get; set; } = null!;
    [Inject] private ImageSourceResolver Resolver { get; set; } = null!;
    [Inject] private ImageSettingsResolver Settings { get; set; } = null!;
    [Inject] private ImageVariantCache Cache { get; set; } = null!;
    [Inject] private IImageEncoder Encoder { get; set; } = null!;
    [Inject] private ImageRequirementCollector Collector { get; set; } = null!;
    [Inject] private DevVariantRegistry DevRegistry { get; set; } = null!;
    [Inject] private BevelExportState Export { get; set; } = null!;
    [Inject] private ILogger<BevelImage> Logger { get; set; } = null!;

    /// <inheritdoc />
    protected override async Task OnParametersSetAsync()
    {
        _variants.Clear();
        _srcset = "";
        _width = _height = null;
        _loading = Priority ? "eager" : "lazy";
        _fetchPriority = Priority ? "high" : null;
        _fallbackSrc = Links.Asset(Src);

        var exporting = Export.Active;
        var result = Resolver.TryResolve(Src);
        if (result.Source is not { } source)
        {
            // Export fails loudly so a broken image cannot ship; dev warns and renders the plain tag.
            if (exporting) throw new ImageDiagnosticException(Diagnostics.SourceUnresolved, result.Error!, formatted: true);
            Logger.LogWarning("{Message}", result.Error!.Replace("error BEVEL131", "warning BEVEL131", StringComparison.Ordinal));
            return;
        }

        _fallbackSrc = Links.Asset(source.SitePath);
        var s = Settings.Resolve(source.SitePath);
        if (s.Skip) return;

        var widths = Widths is { Count: > 0 } w ? w.Distinct().Order().ToArray() : [.. s.Widths];
        if (widths.Any(static x => x <= 0)) throw new ImageDiagnosticException(Diagnostics.InvalidOptions, "BevelImage Widths must be positive.");
        var quality = Quality ?? s.Quality;
        if (quality is < 1 or > 100) throw new ImageDiagnosticException(Diagnostics.InvalidOptions, $"BevelImage Quality must be 1-100, got {quality}.");
        var lossless = Lossless ?? s.Lossless;
        _sizes = Sizes ?? s.Sizes;

        ImageProbe probe;
        await using (var stream = new FileStream(source.PhysicalPath, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, true))
            probe = await Encoder.ProbeAsync(stream, source.PhysicalPath);
        if (probe.ShouldPassThrough)
        {
            if (probe.DiagnosticCode is { } code)
                Logger.LogWarning(Diagnostics.EventFor(code), "{Message}",
                    Diagnostics.FormatAs("warning", code, $"'{source.SitePath}' is served as-is. {probe.Message}"));
            return;
        }

        _width = probe.Width;
        _height = probe.Height;

        // Never upscale: keep configured widths below the source width, and add the source width itself.
        var candidates = widths.Where(x => x < probe.Width).Append(probe.Width).Distinct().Order().ToArray();
        // Variants are only recorded/registered once the final list is known, so the files written (export) or served (dev)
        // are exactly the ones the rendered srcset lists.
        var kept = new List<(string Rel, ImageVariantResult Result, VariantSpec Spec)>();
        foreach (var width in candidates)
        {
            var spec = new VariantSpec(width, quality, lossless);
            var r = await Cache.GetOrCreateAsync(source.PhysicalPath, spec);
            if (r.PassThrough is PassThroughReason.TooLarge or PassThroughReason.Unreadable)
            {
                // The probe passed but the encode stage could not use the source: the same BEVEL132/133 warning as the probe stage, once per image.
                var code = r.PassThrough == PassThroughReason.TooLarge ? Diagnostics.SourceTooLarge : Diagnostics.EncodeFailed;
                Logger.LogWarning(Diagnostics.EventFor(code), "{Message}",
                    Diagnostics.FormatAs("warning", code, $"'{source.SitePath}' is served as-is. {r.Message}"));
                kept.Clear(); // all variants are dropped and a plain <img> is rendered
                break;
            }

            if (!r.Kept || r.Path is null || r.Key is null) continue;

            var rel = VariantPathBuilder.Build(source.DecodedPath, width, r.Key);
            kept.Add((rel, r, spec));
        }

        var sourceBytes = kept.Count > 0 && exporting ? new FileInfo(source.PhysicalPath).Length : 0;
        var run = exporting && kept.Count > 0
            ? Export.Run ?? throw new InvalidOperationException(
                "Bevel.Images: <BevelImage> rendered in an export scope that has no export run (BevelExportState.Run is not set).")
            : null;
        foreach (var (rel, r, spec) in kept)
        {
            if (exporting) Collector.Record(rel, r.Path!, r.Key!, sourceBytes, run);
            else DevRegistry.Register(rel, source.PhysicalPath, spec, r.Key!, source.SitePath);
            _variants.Add((Links.Asset(VariantPathBuilder.ToUrl(rel)), r.Width > 0 ? r.Width : spec.Width));
        }

        _srcset = string.Join(", ", _variants.Select(v => string.Create(CultureInfo.InvariantCulture, $"{v.Url} {v.Width}w")));
    }
}
