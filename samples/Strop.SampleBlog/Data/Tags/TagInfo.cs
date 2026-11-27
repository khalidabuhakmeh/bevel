namespace Strop.SampleBlog.Data;

public sealed record TagInfo(
    string Name,
    string Slug,
    int PostCount,
    IReadOnlyList<string> PostSlugs);
