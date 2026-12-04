using System.Text.Json.Serialization;

namespace Bevel;

/// <summary>Health of a panel.</summary>
public enum DevToolsPanelStatus
{
    /// <summary>Everything is fine.</summary>
    Ok = 0,

    /// <summary>Informational.</summary>
    Info = 1,

    /// <summary>Something needs attention.</summary>
    Warning = 2,

    /// <summary>Something is wrong (also used when a panel failed).</summary>
    Error = 3,

    /// <summary>The panel has nothing to show (for example no export yet).</summary>
    Unavailable = 4
}

/// <summary>How current a panel's data is.</summary>
public enum DevToolsFreshness
{
    /// <summary>Read from the running app just now.</summary>
    Live = 0,

    /// <summary>Read from the last export (see <see cref="DevToolsPanelResult.AsOf" />).</summary>
    LastExport = 1,

    /// <summary>Unknown.</summary>
    Unknown = 2
}

/// <summary>Visual tone of a badge or cell.</summary>
public enum DevToolsTone
{
    /// <summary>Default.</summary>
    Neutral = 0,

    /// <summary>Good.</summary>
    Success = 1,

    /// <summary>Informational.</summary>
    Info = 2,

    /// <summary>Warning.</summary>
    Warning = 3,

    /// <summary>Error.</summary>
    Error = 4
}

/// <summary>
///     What a panel returns: a status, a short summary for the toolbar badge, and data blocks. Bevel sanitizes every
///     string and link before it is serialized or rendered. Data only: no HTML, no script.
/// </summary>
public sealed record DevToolsPanelResult
{
    /// <summary>Health of the panel.</summary>
    public DevToolsPanelStatus Status { get; init; } = DevToolsPanelStatus.Ok;

    /// <summary>How current the data is.</summary>
    public DevToolsFreshness Freshness { get; init; } = DevToolsFreshness.Live;

    /// <summary>When the data was produced, for <see cref="DevToolsFreshness.LastExport" /> data.</summary>
    public DateTimeOffset? AsOf { get; init; }

    /// <summary>Short text for the toolbar badge, for example <c>abc1234 · main</c>.</summary>
    public string? Summary { get; init; }

    /// <summary>A number for the toolbar badge (issues, warnings), if the panel has one.</summary>
    public int? Count { get; init; }

    /// <summary>The panel's content.</summary>
    public IReadOnlyList<DevToolsBlock> Blocks { get; init; } = [];

    /// <summary>A result with <see cref="DevToolsPanelStatus.Ok" /> and the given blocks.</summary>
    public static DevToolsPanelResult Ok(string? summary = null, params DevToolsBlock[] blocks)
    {
        return new DevToolsPanelResult { Summary = summary, Blocks = blocks };
    }

    /// <summary>A result with <see cref="DevToolsPanelStatus.Unavailable" /> and an explanation.</summary>
    public static DevToolsPanelResult Unavailable(string message)
    {
        return new DevToolsPanelResult
        {
            Status = DevToolsPanelStatus.Unavailable, Freshness = DevToolsFreshness.Unknown, Summary = message,
            Blocks = [new DevToolsTextBlock(message)]
        };
    }
}

/// <summary>
///     A piece of panel content. Only the sealed subtypes below exist; there is no way to pass markup. Serialized with a
///     <c>kind</c> discriminator.
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(DevToolsKeyValueBlock), "keyValues")]
[JsonDerivedType(typeof(DevToolsTableBlock), "table")]
[JsonDerivedType(typeof(DevToolsBadgeListBlock), "badges")]
[JsonDerivedType(typeof(DevToolsTextBlock), "text")]
[JsonDerivedType(typeof(DevToolsLinkListBlock), "links")]
[JsonDerivedType(typeof(DevToolsCodeBlock), "code")]
[JsonDerivedType(typeof(DevToolsImageBlock), "image")]
[JsonDerivedType(typeof(DevToolsImageGridBlock), "imageGrid")]
[JsonDerivedType(typeof(DevToolsItemListBlock), "itemList")]
[JsonDerivedType(typeof(DevToolsPageHeadBlock), "pageHead")]
public abstract record DevToolsBlock
{
    internal DevToolsBlock()
    {
    }
}

/// <summary>One label/value row; <paramref name="Href" /> makes the value a link.</summary>
public sealed record DevToolsKeyValueRow(string Label, string Value, string? Href = null);

/// <summary>Label/value rows.</summary>
public sealed record DevToolsKeyValueBlock(IReadOnlyList<DevToolsKeyValueRow> Rows, string? Title = null) : DevToolsBlock;

/// <summary>How a table cell is displayed.</summary>
public enum DevToolsCellKind
{
    /// <summary>Plain text.</summary>
    Text = 0,

    /// <summary>Monospaced text.</summary>
    Code = 1,

    /// <summary>A link (<see cref="DevToolsCell.Href" />).</summary>
    Link = 2,

    /// <summary>A badge (<see cref="DevToolsCell.Tone" />).</summary>
    Badge = 3
}

/// <summary>One table cell.</summary>
public sealed record DevToolsCell(string Text, DevToolsCellKind Kind = DevToolsCellKind.Text, string? Href = null,
    DevToolsTone Tone = DevToolsTone.Neutral)
{
    /// <summary>A plain text cell.</summary>
    public static DevToolsCell Plain(string text) => new(text);

    /// <summary>A monospaced cell.</summary>
    public static DevToolsCell Mono(string text) => new(text, DevToolsCellKind.Code);

    /// <summary>A link cell.</summary>
    public static DevToolsCell Link(string text, string href) => new(text, DevToolsCellKind.Link, href);

    /// <summary>A badge cell.</summary>
    public static DevToolsCell Badge(string text, DevToolsTone tone = DevToolsTone.Neutral) =>
        new(text, DevToolsCellKind.Badge, null, tone);
}

/// <summary>A table: column headers and rows of cells.</summary>
public sealed record DevToolsTableBlock(IReadOnlyList<string> Columns, IReadOnlyList<IReadOnlyList<DevToolsCell>> Rows,
    string? Title = null) : DevToolsBlock;

/// <summary>One badge.</summary>
public sealed record DevToolsBadge(string Text, DevToolsTone Tone = DevToolsTone.Neutral);

/// <summary>A list of badges.</summary>
public sealed record DevToolsBadgeListBlock(IReadOnlyList<DevToolsBadge> Badges, string? Title = null) : DevToolsBlock;

/// <summary>Plain text. It is never interpreted as markup.</summary>
public sealed record DevToolsTextBlock(string Text) : DevToolsBlock;

/// <summary>One link.</summary>
public sealed record DevToolsLink(string Text, string Href);

/// <summary>A list of links: absolute <c>http</c>/<c>https</c> URLs or site-relative paths; anything else is dropped.</summary>
public sealed record DevToolsLinkListBlock(IReadOnlyList<DevToolsLink> Links, string? Title = null) : DevToolsBlock;

/// <summary>Preformatted text, such as a JSON snippet. Never interpreted as markup.</summary>
public sealed record DevToolsCodeBlock(string Text, string? Language = null) : DevToolsBlock;

/// <summary>
///     One image. <paramref name="Src" /> must be a site-relative path (for example <c>/og/hello.png</c>): absolute,
///     protocol-relative, <c>javascript:</c> and <c>data:</c> sources are dropped by the sanitizer, which matches the
///     <c>img-src 'self'</c> policy of the dev tools. Dimensions are the image's natural size, used to reserve space.
/// </summary>
public sealed record DevToolsImage(string Src, string Alt, int? Width = null, int? Height = null, string? Caption = null);

/// <summary>A single image, shown as a lazy-loaded thumbnail that opens full size in a new tab on click.</summary>
public sealed record DevToolsImageBlock(string Src, string Alt, int? Width = null, int? Height = null,
    string? Caption = null, string? Title = null) : DevToolsBlock;

/// <summary>A grid of image thumbnails (same rules as <see cref="DevToolsImageBlock" />).</summary>
public sealed record DevToolsImageGridBlock(IReadOnlyList<DevToolsImage> Images, string? Title = null) : DevToolsBlock;

/// <summary>One entry of a <see cref="DevToolsItemListBlock" />. Plain data: <see cref="Link" /> goes through the URL rule.</summary>
/// <param name="Title">The main line, shown in monospace (for example a property name).</param>
/// <param name="Badge">A badge in the header row (for example the severity).</param>
/// <param name="Code">A short code shown next to the badge, in monospace.</param>
/// <param name="Text">A short sentence. Keep URLs out of it; use <paramref name="Link" />.</param>
/// <param name="Meta">Muted monospace detail line.</param>
/// <param name="Link">A link shown at the right of the header row.</param>
public sealed record DevToolsItem(string Title, DevToolsBadge? Badge = null, string? Code = null, string? Text = null,
    string? Meta = null, DevToolsLink? Link = null);

/// <summary>A stacked list of items: header row (badge, code, link), title, text and meta. Never overflows horizontally.</summary>
public sealed record DevToolsItemListBlock(IReadOnlyList<DevToolsItem> Items, string? Title = null) : DevToolsBlock;

/// <summary>What <see cref="DevToolsPageHeadBlock" /> asks the toolbar to show from the page it is open on.</summary>
public enum DevToolsPageHeadVariant
{
    /// <summary>The page's meta tags, canonical link and JSON-LD, with SEO checks.</summary>
    Meta = 0,

    /// <summary>The card image (<c>og:image</c>) the page emits.</summary>
    SocialImage = 1
}

/// <summary>
///     A placeholder for the current page's head tags. It carries no data: the toolbar reads the head of the page it is
///     injected into, in the browser, and nothing it reads is sent to the server, the API or the <c>/_bevel</c> page, which
///     show a fixed sentence instead. The values reflect the current DOM, not necessarily what the server sent.
///     <para>
///         <see cref="LocalCardPaths" /> (variant <see cref="DevToolsPageHeadVariant.SocialImage" /> only) is configuration
///         the server knows, never a value read from the page: site-relative card routes the toolbar may load when the
///         page names them under the production URL. The sanitizer keeps at most 64 site-relative paths of 300 characters.
///     </para>
/// </summary>
public sealed record DevToolsPageHeadBlock(DevToolsPageHeadVariant Variant, IReadOnlyList<string>? LocalCardPaths = null) : DevToolsBlock;
