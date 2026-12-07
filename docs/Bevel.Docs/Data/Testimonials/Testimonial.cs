namespace Bevel.Docs.Data;

/// <summary>
///     One quote on the home page, from <c>Data/Testimonials/testimonials.yml</c>. Newest first. Only <see cref="Quote" /> and
///     <see cref="Name" /> are required. <see cref="Url" /> (the source post) and <see cref="Avatar" /> (a site-relative local image) are optional.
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
    string? Date)
{
    /// <summary>Up to two initials for the monogram avatar.</summary>
    public string Initials => string.Concat(Name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(static w => char.ToUpperInvariant(w[0])));
}
