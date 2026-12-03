using Bevel.SocialCards.Internal;

namespace Bevel.SocialCards;

/// <summary>Options for Bevel.SocialCards. Pre-1.0: the surface may change.</summary>
public sealed class BevelSocialCardOptions
{
    private readonly Dictionary<string, Type> _templates = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The reserved template name that resolves to the site template.</summary>
    public const string DefaultTemplateName = "default";

    /// <summary>Image width in pixels. Default 1200.</summary>
    public int Width { get; set; } = 1200;

    /// <summary>Image height in pixels. Default 630.</summary>
    public int Height { get; set; } = 630;

    /// <summary>Site-wide background image path (web root or content root relative).</summary>
    public string? Background { get; set; }

    /// <summary>Fonts emitted as <c>@font-face</c> rules, in addition to the bundled Inter.</summary>
    public IList<SocialCardFont> Fonts { get; } = [];

    /// <summary>Site-wide stylesheets appended after the package and style preset CSS.</summary>
    public IList<string> Stylesheets { get; } = [];

    /// <summary>Site-wide style preset name.</summary>
    public string? Style { get; set; }

    /// <summary>Site-wide site name shown on cards.</summary>
    public string? SiteName { get; set; }

    /// <summary>Site-wide card defaults (including <see cref="SocialCardData.Layout"/>), used when neither card nor mapping set a member.</summary>
    public SocialCardData Defaults { get; set; } = new();

    /// <summary>Path or absolute URL of the image <c>&lt;SocialCardImage /&gt;</c> falls back to when a page has no generated or explicit image.</summary>
    public string? DefaultImage { get; set; }

    /// <summary>Width of <see cref="DefaultImage"/>, when known.</summary>
    public int? DefaultImageWidth { get; set; }

    /// <summary>Height of <see cref="DefaultImage"/>, when known.</summary>
    public int? DefaultImageHeight { get; set; }

    /// <summary>
    ///     Maximum concurrent renders. <c>null</c> (default) is <c>min(4, ProcessorCount)</c>
    ///     (about 150 MB plus 30 MB per concurrent render).
    /// </summary>
    public int? MaxParallelism { get; set; }

    /// <summary>Cache directory (relative to the content root). <c>null</c> uses <c>obj/bevel/social-card-cache</c>.</summary>
    public string? CachePath { get; set; }

    /// <summary>Use the persistent cache. Default <c>true</c>.</summary>
    public bool CacheEnabled { get; set; } = true;

    /// <summary>Treat missing glyphs (BEVEL104) as errors instead of warnings. Default <c>false</c>.</summary>
    public bool FailOnMissingGlyphs { get; set; }

    /// <summary>
    ///     Sets the site template used when neither the card (<see cref="SocialCardData.Template"/>) nor a mapping chooses one.
    ///     Without it the built-in card is used. <typeparamref name="TTemplate"/> must derive from
    ///     <see cref="SocialCardComponent"/>; other types do not compile.
    /// </summary>
    /// <example><code>o.UseTemplate&lt;MyCard&gt;();   // o.UseTemplate&lt;string&gt;() does not compile</code></example>
    public BevelSocialCardOptions UseTemplate<TTemplate>() where TTemplate : SocialCardComponent
    {
        SiteTemplate = typeof(TTemplate);
        return this;
    }

    /// <summary>
    ///     Registers a named template that cards select with <see cref="SocialCardData.Template"/>. Names are case-insensitive;
    ///     duplicates and the reserved name <c>default</c> fail with BEVEL105.
    /// </summary>
    public BevelSocialCardOptions AddTemplate<TTemplate>(string name) where TTemplate : SocialCardComponent
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new BevelSocialCardException(Diagnostics.InvalidOptions, "A template name cannot be empty.");
        }

        name = name.Trim();
        if (string.Equals(name, DefaultTemplateName, StringComparison.OrdinalIgnoreCase))
        {
            throw new BevelSocialCardException(Diagnostics.InvalidOptions,
                $"'{DefaultTemplateName}' is a reserved template name (it selects the site template). Use UseTemplate<{typeof(TTemplate).Name}>() or choose another name.");
        }

        if (_templates.TryGetValue(name, out var existing))
        {
            throw new BevelSocialCardException(Diagnostics.InvalidOptions,
                $"A template named '{name}' is already registered ({existing.Name}); names are case-insensitive.");
        }

        _templates.Add(name, typeof(TTemplate));
        return this;
    }

    internal Type? SiteTemplate { get; private set; }

    internal IReadOnlyDictionary<string, Type> NamedTemplates => _templates;

    internal int EffectiveMaxParallelism => MaxParallelism ?? SocialCardHtmlEngine.DefaultMaxParallelism;

    /// <summary>Validates values; <paramref name="contentRoot"/> resolves relative font and background paths.</summary>
    internal IReadOnlyList<string> Validate(string? contentRoot)
    {
        var errors = new List<string>();
        if (Width <= 0) errors.Add($"{nameof(Width)} must be greater than zero (was {Width}).");
        if (Height <= 0) errors.Add($"{nameof(Height)} must be greater than zero (was {Height}).");
        if (MaxParallelism is < 1) errors.Add($"{nameof(MaxParallelism)} must be at least 1 (was {MaxParallelism}).");
        if (DefaultImageWidth is <= 0) errors.Add($"{nameof(DefaultImageWidth)} must be greater than zero.");
        if (DefaultImageHeight is <= 0) errors.Add($"{nameof(DefaultImageHeight)} must be greater than zero.");
        if (Defaults is null) errors.Add($"{nameof(Defaults)} cannot be null.");

        foreach (var f in Fonts)
        {
            if (string.IsNullOrWhiteSpace(f.Family)) errors.Add("A font has an empty Family.");
            if (string.IsNullOrWhiteSpace(f.Path))
            {
                errors.Add($"Font '{f.Family}' has an empty Path.");
            }
            else if (!File.Exists(Resolve(f.Path, contentRoot)))
            {
                errors.Add($"BEVEL101: font file for '{f.Family}' not found: {Resolve(f.Path, contentRoot)}");
            }
        }

        return errors;

        static string Resolve(string p, string? root) =>
            Path.IsPathRooted(p) || root is null ? p : Path.GetFullPath(p, root);
    }
}
