namespace Bevel.Docs.Data;

/// <summary>
///     One quote on the home page, from <c>Data/Testimonials/testimonials.yml</c>. Newest first. Only <see cref="Quote" />,
///     <see cref="Name" /> and <see cref="Url" /> (the original post) are required.
/// </summary>
[DataSource("Testimonials", "Data/Testimonials/testimonials.yml")]
public sealed record Testimonial(
    string Quote,
    string Name,
    string Url,
    string? Handle,
    string? Role,
    string? Site,
    string? Date)
{
    /// <summary>Up to two initials for the monogram avatar.</summary>
    public string Initials => string.Concat(Name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(static w => char.ToUpperInvariant(w[0])));
}
