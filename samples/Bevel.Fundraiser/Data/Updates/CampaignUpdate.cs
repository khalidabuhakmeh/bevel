using Bevel.Markdown;

namespace Bevel.Fundraiser.Data;

// Markdown + front matter. Feeds /updates/{Slug}, syndication feeds, and social cards.
[DataSource("Updates", "./*.md", OrderBy = "PostedDate desc")]
[Process<ValidateUpdate>]
public sealed record CampaignUpdate(
    [Unique(IgnoreCase = true)] string Slug,
    int Number,
    string Title,
    DateOnly PostedDate,
    string Photo,
    string Summary,
    string RawMarkdown,
    [Process<ExcerptProcessor>(nameof(RawMarkdown))] string Excerpt = "")
{
    /// <summary>Social cards resolve backgrounds relative to wwwroot, without a leading slash.</summary>
    public string CardPhotoAsset => Photo.TrimStart('/');
}
