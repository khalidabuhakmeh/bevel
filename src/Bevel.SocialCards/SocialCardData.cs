namespace Bevel.SocialCards;

/// <summary>
///     The data behind one social card: what the selector passed to <c>MapSocialCards</c> returns, what a template renders
///     and, optionally, what a content author writes in front matter (<c>card: { title: …, layout: { showTags: false } }</c>).
///     Unsealed so you can derive (<c>record MyCardData : SocialCardData</c>) and read extra members from an
///     <see cref="SocialCardComponent{TData}"/>. Every member is init-only and every member except
///     <see cref="Title"/>, <see cref="Description"/>, <see cref="Date"/> and <see cref="Tags"/> may be left unset to inherit
///     from the mapping, the site options or the built-in defaults.
/// </summary>
/// <remarks>
///     Data files need <c>using Bevel.SocialCards;</c> (Prebuild does not read <c>_Imports.razor</c>).
/// </remarks>
public record SocialCardData
{
    /// <summary>Card title. Required; a blank title is an error when a card is rendered.</summary>
    public string Title { get; init; } = "";

    /// <summary>Optional description shown under the title.</summary>
    public string? Description { get; init; }

    /// <summary>Site name shown in the footer. <c>null</c> inherits the mapping/site <see cref="BevelSocialCardOptions.SiteName"/>.</summary>
    public string? SiteName { get; init; }

    /// <summary>Optional date shown in the footer.</summary>
    public DateTimeOffset? Date { get; init; }

    /// <summary>
    ///     Tags shown as chips in the footer. Never defaulted from the mapping or site. An array (not
    ///     <c>IReadOnlyList&lt;string&gt;</c>) because Bevel's typed YAML/front-matter loader (YamlDotNet) cannot bind
    ///     <c>IReadOnlyList&lt;T&gt;</c>; arrays bind from YAML, JSON and Markdown front matter alike.
    /// </summary>
    public string[] Tags { get; init; } = [];

    /// <summary>
    ///     Name of a template registered with <see cref="BevelSocialCardOptions.AddTemplate{TTemplate}(string)"/>
    ///     (case-insensitive; <c>default</c> is the site template). Wins over a mapping's <c>UseTemplate</c>.
    /// </summary>
    public string? Template { get; init; }

    /// <summary>Name of a built-in style preset.</summary>
    public string? Style { get; init; }

    /// <summary>Background image path (relative to the web root or content root) used instead of the style/site background.</summary>
    public string? Background { get; init; }

    /// <summary>Extra stylesheets (paths) appended after every other stylesheet.</summary>
    public string[]? Stylesheets { get; init; }

    /// <summary>Text direction: <c>auto</c> (default), <c>ltr</c> or <c>rtl</c>.</summary>
    public string? Dir { get; init; }

    /// <summary>Layout overrides. Only members you set are overridden; the rest are inherited (see <see cref="SocialCardLayout"/>).</summary>
    public SocialCardLayout? Layout { get; init; }
}
