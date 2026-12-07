namespace Bevel.Docs.Data;

/// <summary>
///     One quote on the home page, from <c>Data/Testimonials/testimonials.yml</c>. Newest first. Only <see cref="Quote" /> and
///     <see cref="Name" /> are required. <see cref="Url" /> (the source post) and <see cref="Avatar" /> (a site-relative local image) are optional. <see cref="Highlight" /> is an exact substring of <see cref="Quote" /> shown with a marker.
/// </summary>
[DataSource("Testimonials", "Data/Testimonials/testimonials.yml")]
public sealed record Testimonial(
    string Quote,
    string Name,
    string? Url,
    string? Avatar,
    string? Handle,
    string? Role,
    string? Site,
    string? Date,
    string? Highlight)
{
    /// <summary>The quote split around <see cref="Highlight" /> (before, marked, after). Without a match the whole quote is the first part.</summary>
    public (string Before, string Marked, string After) QuoteParts()
    {
        if (Highlight is not { Length: > 0 }) return (Quote, "", "");
        var i = Quote.IndexOf(Highlight, StringComparison.Ordinal);
        return i < 0 ? (Quote, "", "") : (Quote[..i], Highlight, Quote[(i + Highlight.Length)..]);
    }

    /// <summary>Up to two initials for the monogram avatar.</summary>
    public string Initials => string.Concat(Name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(static w => char.ToUpperInvariant(w[0])));
}
