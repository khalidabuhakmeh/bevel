namespace Bevel;

/// <summary>A person credited on a feed or a feed item.</summary>
/// <param name="Name">Display name.</param>
public sealed record BevelFeedAuthor(string Name)
{
    /// <summary>Email address. RSS 2.0 only emits <c>author</c> (and <c>managingEditor</c>) when this is a plausible <c>local@domain</c> address and omits it otherwise; Atom emits <c>email</c>.</summary>
    public string? Email { get; init; }

    /// <summary>Home page of the author: an absolute http(s) URL or a root-relative URL such as <c>links.Asset("/about")</c>.</summary>
    public string? Url { get; init; }
}
