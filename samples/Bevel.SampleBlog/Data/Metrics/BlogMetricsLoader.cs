namespace Bevel.SampleBlog.Data;

[DependsOn("Posts", "Posts.Tags", "Authors")]
public sealed class BlogMetricsLoader : IBevelDataLoader<BlogMetrics>
{
    public string Name => "Metrics";

    public Task<BlogMetrics> LoadAsync(BevelLoadContext context, CancellationToken cancellationToken = default)
    {
        var posts = context.Get<IReadOnlyList<BlogPost>>("Posts");
        var tags = context.Get<IReadOnlyList<Group<BlogPost>>>("Posts.Tags");
        var authors = context.Get<IReadOnlyList<Author>>("Authors");

        var metrics = new BlogMetrics(
            posts.Count,
            tags.Count,
            authors.Count,
            posts.Sum(static p => p.WordCount),
            posts.Sum(static p => p.ReadingMinutes),
            posts.Count > 0 ? posts.Max(static p => p.Date) : DateOnly.FromDateTime(DateTime.UtcNow));

        context.Log(
            $"Compiled {metrics.TotalPosts} posts ({metrics.TotalWords} words) across {metrics.TotalTags} tags.");
        return Task.FromResult(metrics);
    }
}
