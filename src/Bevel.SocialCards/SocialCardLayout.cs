namespace Bevel.SocialCards;

/// <summary>Where the logo sits on the default card.</summary>
public enum SocialCardLogoPosition
{
    /// <summary>No logo.</summary>
    None,

    /// <summary>Top-left corner.</summary>
    TopLeft,

    /// <summary>Top-right corner.</summary>
    TopRight,

    /// <summary>Bottom-right corner.</summary>
    BottomRight,
}

/// <summary>
///     Layout switches for a card. Every member is nullable: <c>null</c> means "inherit" (card → mapping → site → built-in),
///     merged per member, so <c>layout: { showTags: false }</c> changes only <see cref="ShowTags"/>.
///     Templates read the merged, non-null <see cref="ResolvedSocialCardLayout"/> from <see cref="SocialCardComponent.Layout"/>,
///     not this type.
/// </summary>
public record SocialCardLayout
{
    /// <summary>Logo position.</summary>
    public SocialCardLogoPosition? LogoPosition { get; init; }

    /// <summary>Show the footer row.</summary>
    public bool? ShowFooter { get; init; }

    /// <summary>Show tag chips in the footer.</summary>
    public bool? ShowTags { get; init; }

    /// <summary>Show the date in the footer.</summary>
    public bool? ShowDate { get; init; }

    /// <summary>Maximum title lines before an ellipsis.</summary>
    public int? TitleMaxLines { get; init; }

    /// <summary>Maximum description lines before an ellipsis.</summary>
    public int? DescriptionMaxLines { get; init; }

    /// <summary>The built-in values: top-left logo, footer, tags and date shown, 3 title lines, 2 description lines.</summary>
    public static SocialCardLayout BuiltIn { get; } = new()
    {
        LogoPosition = SocialCardLogoPosition.TopLeft,
        ShowFooter = true,
        ShowTags = true,
        ShowDate = true,
        TitleMaxLines = 3,
        DescriptionMaxLines = 2,
    };
}

/// <summary>The fully merged layout a template renders: no member is ever <c>null</c>.</summary>
/// <param name="LogoPosition">Logo position.</param>
/// <param name="ShowFooter">Show the footer row.</param>
/// <param name="ShowTags">Show tag chips.</param>
/// <param name="ShowDate">Show the date.</param>
/// <param name="TitleMaxLines">Maximum title lines.</param>
/// <param name="DescriptionMaxLines">Maximum description lines.</param>
public sealed record ResolvedSocialCardLayout(
    SocialCardLogoPosition LogoPosition,
    bool ShowFooter,
    bool ShowTags,
    bool ShowDate,
    int TitleMaxLines,
    int DescriptionMaxLines);
