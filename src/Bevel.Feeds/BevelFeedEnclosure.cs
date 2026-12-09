namespace Bevel;

/// <summary>A file attached to a feed item, such as an audio file or a download.</summary>
/// <param name="Url">Absolute http(s) URL or root-relative URL (already carrying the path base, for example from <c>links.Asset</c>).</param>
/// <param name="MediaType">MIME type, such as <c>audio/mpeg</c>.</param>
/// <param name="Length">Size in bytes; must not be negative.</param>
public sealed record BevelFeedEnclosure(string Url, string MediaType, long Length);
