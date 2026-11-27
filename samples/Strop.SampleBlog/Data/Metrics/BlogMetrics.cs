namespace Strop.SampleBlog.Data;

public sealed record BlogMetrics(
    int TotalPosts,
    int TotalTags,
    int TotalAuthors,
    int TotalWords,
    int TotalReadingMinutes,
    DateOnly LatestPublishedOn);
