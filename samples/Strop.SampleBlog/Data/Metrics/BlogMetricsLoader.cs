namespace Strop.SampleBlog.Data;

[StropDependsOn("Posts", "Posts.Tags", "Authors")]
public sealed class BlogMetricsLoader(IReadingTimeCalculator readingTime) : IStropDataLoader<BlogMetrics>
{
    public string Name => "Metrics";

    public Task<BlogMetrics> LoadAsync(StropLoadContext context, CancellationToken cancellationToken = default)
    {
        var posts = context.Get<IReadOnlyList<BlogPost>>("Posts");
        var tags = context.Get<IReadOnlyList<Group<BlogPost>>>("Posts.Tags");
        var authors = context.Get<IReadOnlyList<Author>>("Authors");

        var metrics = new BlogMetrics(
            posts.Count,
            tags.Count,
            authors.Count,
            posts.Sum(static p => p.WordCount),
            posts.Sum(p => readingTime.Minutes(p.WordCount)),
            posts.Count > 0 ? posts.Max(static p => p.Date) : DateOnly.FromDateTime(DateTime.UtcNow));

        context.Log(
            $"Compiled {metrics.TotalPosts} posts ({metrics.TotalWords} words) across {metrics.TotalTags} tags.");
        return Task.FromResult(metrics);
    }
}
