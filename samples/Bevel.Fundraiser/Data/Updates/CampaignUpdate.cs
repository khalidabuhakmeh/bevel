using Bevel.Markdown;

namespace Bevel.Fundraiser.Data;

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
    public string CardPhotoAsset => Photo.TrimStart('/');
}
