namespace Bevel.Docs.Data;

/// <summary>
///     One message for the sponsor card in the "On this page" rail, from <c>Data/Sponsor/sponsor.yml</c>.
///     <see cref="Id" /> is required and unique; a page can pick a message with the front matter key <c>sponsor: {id}</c>.
///     <see cref="Match" /> lists URL prefixes (such as <c>/deploy/</c>); the longest prefix of the page URL wins. An entry with no
///     <see cref="Match" /> is the default. <see cref="Cta" /> is the button text, and <see cref="Url" /> overrides the GitHub Sponsors link.
/// </summary>
[DataSource("SponsorMessages", "Data/Sponsor/sponsor.yml")]
public sealed record SponsorMessage(
    [Unique(IgnoreCase = true)] string Id,
    string Title,
    string Body,
    IReadOnlyList<string>? Match = null,
    string Cta = "Sponsor Bevel",
    string? Url = null)
{
    /// <summary>The GitHub Sponsors page, used when <see cref="Url" /> is not set.</summary>
    public const string DefaultUrl = "https://github.com/sponsors/khalidabuhakmeh";

    /// <summary>The link the button points to.</summary>
    public string Href => string.IsNullOrWhiteSpace(Url) ? DefaultUrl : Url;
}
