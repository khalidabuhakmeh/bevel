using System.Reflection;
using Markdig;

namespace Bevel.Markdown;

/// <summary>Options for Bevel Markdown. Pre-1.0: the surface may change.</summary>
public sealed class BevelMarkdownOptions
{
    private readonly List<Action<MarkdownPipelineBuilder>> _pipeline = [];
    private int _wordsPerMinute = 200;
    private int? _excerptMaxLength;

    /// <summary>Apply the default extensions (advanced extensions and GitHub-style heading ids). Default <c>true</c>.</summary>
    public bool UseDefaults { get; set; } = true;

    /// <summary>
    ///     Allow raw HTML in Markdown. Default <c>true</c>, which is meant for content you write yourself.
    ///     <c>false</c> removes raw HTML (<c>DisableHtml</c>) and replaces <c>javascript:</c>, <c>vbscript:</c> and unsafe
    ///     <c>data:</c> link, image and autolink URLs with <c>#</c> (<c>data:image/*</c> stays for images, except SVG);
    ///     <see cref="IBevelMarkdown.FirstImage(string)"/> skips such images. It is NOT a full HTML sanitizer: for content
    ///     from untrusted people, also run the output through a dedicated HTML sanitizer with a URL-scheme allowlist.
    /// </summary>
    public bool AllowRawHtml { get; set; } = true;

    /// <summary>Reading speed used by <see cref="IBevelMarkdown.ReadingMinutes(string)"/>. Default 200.</summary>
    public int WordsPerMinute
    {
        get => _wordsPerMinute;
        set => _wordsPerMinute = value > 0 ? value : throw new ArgumentOutOfRangeException(nameof(value), "Must be greater than zero.");
    }

    /// <summary>Marker that ends the excerpt. Default <c>&lt;!--more--&gt;</c>.</summary>
    public string ExcerptMarker { get; set; } = "<!--more-->";

    /// <summary>
    ///     Maximum excerpt length in characters, not counting the trailing <c>…</c> added when text is cut;
    ///     <c>null</c> (default) means no limit.
    /// </summary>
    public int? ExcerptMaxLength
    {
        get => _excerptMaxLength;
        set => _excerptMaxLength = value is null or > 0 ? value : throw new ArgumentOutOfRangeException(nameof(value), "Must be greater than zero.");
    }

    /// <summary>
    ///     Preview: shape may change before 1.0. Extra assemblies scanned for <see cref="MarkdownComponentAttribute"/> classes.
    /// </summary>
    public IList<Assembly> ComponentAssemblies { get; } = [];

    /// <summary>Preview: shape may change before 1.0. Also scan the entry assembly for components. Default <c>true</c>.</summary>
    public bool ScanEntryAssembly { get; set; } = true;

    /// <summary>Preview: shape may change before 1.0. When component tags are recognized. Default <see cref="MarkdownComponentTags.Auto"/>.</summary>
    public MarkdownComponentTags ComponentTags { get; set; } = MarkdownComponentTags.Auto;

    /// <summary>Adds extra pipeline configuration, applied after the defaults. May be called more than once.</summary>
    public BevelMarkdownOptions Pipeline(Action<MarkdownPipelineBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        _pipeline.Add(configure);
        return this;
    }

    /// <summary>
    ///     Builds the pipeline. The component extension is added after the user's configuration and BEFORE
    ///     <c>DisableHtml()</c>; it inserts its own parser (ahead of <c>HtmlBlockParser</c>, or first when HTML is disabled), so
    ///     it does not depend on raw HTML. <see cref="MarkdownComponentTags.Auto"/> consults <paramref name="registry"/> here
    ///     (which scans once); <see cref="MarkdownComponentTags.Always"/> never touches it (deferred binding).
    /// </summary>
    internal MarkdownPipeline BuildPipeline(Internal.ComponentRegistry? registry = null)
    {
        var builder = new MarkdownPipelineBuilder();
        if (UseDefaults)
        {
            builder.UseAdvancedExtensions().UseAutoIdentifiers(Markdig.Extensions.AutoIdentifiers.AutoIdentifierOptions.GitHub);
        }

        foreach (var configure in _pipeline)
        {
            configure(builder);
        }

        switch (ComponentTags)
        {
            case MarkdownComponentTags.Always:
                builder.Extensions.Add(new Internal.ComponentExtension(null));
                break;
            case MarkdownComponentTags.Auto:
                registry ??= new Internal.ComponentRegistry(this);
                if (registry.Names.Count > 0)
                {
                    builder.Extensions.Add(new Internal.ComponentExtension(registry.IsRegistered));
                }

                break;
        }

        if (!AllowRawHtml)
        {
            builder.DisableHtml();
        }

        return builder.Build();
    }
}
