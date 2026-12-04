// Property names mirror schema.org / Google structured-data properties; per-property XML docs are omitted on purpose.
#pragma warning disable CS1591

namespace Bevel.StructuredData;

/// <summary>Base for schema.org node records. Immutable; use <c>with</c> to derive variants.</summary>
public abstract record StructuredDataNode
{
    internal StructuredDataNode() { }

    /// <summary>Optional <c>@id</c>: an absolute http(s) URL or a site-relative path. See <see cref="StructuredDataIds"/>.</summary>
    public string? Id { get; init; }

    /// <summary>
    ///     Extra properties merged last, so they may add or replace ordinary properties. Keys <c>@id</c> and <c>@type</c> are
    ///     ignored (with a BEVEL120 warning); set <see cref="Id"/> instead. String values are not URL-validated.
    /// </summary>
    public IReadOnlyDictionary<string, object?>? Extra { get; init; }
}

/// <summary>A reference to a node elsewhere in the graph: <c>{"@id": ...}</c>.</summary>
public sealed record NodeRef : StructuredDataNode
{
    /// <summary>Creates a reference to <paramref name="id"/>.</summary>
    public NodeRef(string id) => Id = id;
}

/// <summary>schema.org <c>WebSite</c>.</summary>
public sealed record WebSiteNode : StructuredDataNode
{
    public string? Name { get; init; }
    public string? AlternateName { get; init; }
    public string? Description { get; init; }
    public string? Url { get; init; }
    public string? InLanguage { get; init; }
    /// <summary>Usually a <see cref="NodeRef"/> to the Organization.</summary>
    public StructuredDataNode? Publisher { get; init; }
}

/// <summary>schema.org <c>Organization</c>.</summary>
public sealed record OrganizationNode : StructuredDataNode
{
    public string? Name { get; init; }
    public string? Url { get; init; }
    public string? Logo { get; init; }
    public IReadOnlyList<string>? SameAs { get; init; }
}

/// <summary>schema.org <c>Person</c>.</summary>
public sealed record PersonNode : StructuredDataNode
{
    public string? Name { get; init; }
    public string? Url { get; init; }
    public string? Image { get; init; }
    public IReadOnlyList<string>? SameAs { get; init; }
    public string? JobTitle { get; init; }
    public string? Description { get; init; }
}

/// <summary>schema.org <c>ProfilePage</c> (Google profile page rich result).</summary>
public sealed record ProfilePageNode : StructuredDataNode
{
    public string? Url { get; init; }
    public string? Name { get; init; }
    /// <summary>The Person or Organization the page is about (inline or a <see cref="NodeRef"/>).</summary>
    public StructuredDataNode? MainEntity { get; init; }
    public SchemaDate? DateCreated { get; init; }
    public SchemaDate? DateModified { get; init; }
    /// <summary>Zone for <see cref="DateTime"/> values that are not UTC.</summary>
    public TimeZoneInfo? TimeZone { get; init; }
}

/// <summary>The schema.org type written for an <see cref="ArticleNode"/>.</summary>
public enum ArticleType
{
    Article,
    BlogPosting,
    NewsArticle,
    /// <summary>schema.org <c>TechArticle</c>. Not a Google Article rich-result type: it is valid schema.org but Google will not use it for article rich results.</summary>
    TechArticle,
}

/// <summary>schema.org <c>Article</c> and subtypes.</summary>
public sealed record ArticleNode : StructuredDataNode
{
    public ArticleType Type { get; init; } = ArticleType.Article;
    public string? Headline { get; init; }
    public string? Description { get; init; }
    public string? Url { get; init; }
    public IReadOnlyList<string>? Images { get; init; }
    public SchemaDate? DatePublished { get; init; }
    public SchemaDate? DateModified { get; init; }
    /// <summary>Person or Organization nodes, inline or <see cref="NodeRef"/>s.</summary>
    public IReadOnlyList<StructuredDataNode>? Authors { get; init; }
    public StructuredDataNode? Publisher { get; init; }
    public IReadOnlyList<string>? Keywords { get; init; }
    public int? WordCount { get; init; }
    public string? InLanguage { get; init; }
    public StructuredDataNode? IsPartOf { get; init; }
    /// <summary>Zone for <see cref="DateTime"/> values that are not UTC.</summary>
    public TimeZoneInfo? TimeZone { get; init; }
}

/// <summary>One step of a <see cref="BreadcrumbNode"/>.</summary>
/// <param name="Name">Visible name.</param>
/// <param name="Url">URL (absolute or site-relative); may be <c>null</c> for the last item.</param>
public sealed record BreadcrumbItem(string Name, string? Url = null);

/// <summary>schema.org <c>BreadcrumbList</c>.</summary>
public sealed record BreadcrumbNode : StructuredDataNode
{
    public IReadOnlyList<BreadcrumbItem>? Items { get; init; }
}

/// <summary>schema.org <c>PostalAddress</c>.</summary>
public sealed record PostalAddressNode : StructuredDataNode
{
    public string? StreetAddress { get; init; }
    public string? AddressLocality { get; init; }
    public string? AddressRegion { get; init; }
    public string? PostalCode { get; init; }
    public string? AddressCountry { get; init; }
}

/// <summary>schema.org <c>Place</c>.</summary>
public sealed record PlaceNode : StructuredDataNode
{
    public string? Name { get; init; }
    /// <summary>Structured postal address. Takes precedence over <see cref="AddressText"/> when both are set.</summary>
    public PostalAddressNode? Address { get; init; }
    /// <summary>Plain-text address, written as <c>"address": "..."</c>. Google accepts either form for an Event location.</summary>
    public string? AddressText { get; init; }
    public string? Url { get; init; }
}

/// <summary>schema.org <c>eventStatus</c> values.</summary>
public enum EventStatus { Scheduled, Cancelled, MovedOnline, Postponed, Rescheduled }

/// <summary>schema.org <c>eventAttendanceMode</c> values.</summary>
public enum EventAttendanceMode { Offline, Online, Mixed }

/// <summary>schema.org <c>Event</c> (Google event rich result).</summary>
public sealed record EventNode : StructuredDataNode
{
    public string? Name { get; init; }
    public SchemaDate? StartDate { get; init; }
    public SchemaDate? EndDate { get; init; }
    /// <summary>Physical location (offline or mixed events).</summary>
    public PlaceNode? Location { get; init; }
    /// <summary>URL of the online event (<c>VirtualLocation</c>) for online or mixed events.</summary>
    public string? OnlineUrl { get; init; }
    public string? Description { get; init; }
    public IReadOnlyList<string>? Images { get; init; }
    public EventStatus? Status { get; init; }
    public EventAttendanceMode AttendanceMode { get; init; } = EventAttendanceMode.Offline;
    public StructuredDataNode? Organizer { get; init; }
    public IReadOnlyList<StructuredDataNode>? Performers { get; init; }
    public string? Url { get; init; }
    /// <summary>Ticket offers (<see cref="OfferNode"/>). Google's event guidance only warns when they are incomplete.</summary>
    public IReadOnlyList<OfferNode>? Offers { get; init; }
    /// <summary>Zone used to compute the offset of non-UTC <see cref="DateTime"/> dates.</summary>
    public TimeZoneInfo? TimeZone { get; init; }
}
