namespace Bevel.Feeds.Internal;

internal sealed record ResolvedAuthor(string Name, string? Email, string? Url);

internal sealed record ResolvedEnclosure(string Url, string MediaType, long Length);

internal sealed record ResolvedItem(
    string Id,
    bool IdIsUrl,
    string Url,
    string Title,
    string? Summary,
    string? ContentHtml,
    DateTimeOffset? Published,
    DateTimeOffset? Updated,
    IReadOnlyList<ResolvedAuthor> Authors,
    IReadOnlyList<string> Categories,
    string? ImageUrl,
    ResolvedEnclosure? Enclosure);

internal sealed record ResolvedFeed(
    string Route,
    string Id,
    string Title,
    string Description,
    string Link,
    string SelfUrl,
    string? Language,
    IReadOnlyList<ResolvedAuthor> Authors,
    DateTimeOffset? Updated,
    string? ImageUrl,
    IReadOnlyList<ResolvedItem> Items);
