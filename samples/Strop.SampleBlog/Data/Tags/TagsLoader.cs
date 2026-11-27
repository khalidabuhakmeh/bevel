namespace Strop.SampleBlog.Data;

[StropDataSet("Tags")]
[StropDependsOn("Posts")]
public sealed class TagsLoader : IStropDataLoader<IReadOnlyList<TagInfo>>
{
    public string Name => "Tags";

    public Task<IReadOnlyList<TagInfo>> LoadAsync(StropLoadContext context, CancellationToken cancellationToken = default)
    {
        var posts = context.Get<IReadOnlyList<BlogPost>>("Posts");
        var tags = posts
            .SelectMany(post => post.Tags.Select(tag => (Tag: tag, Post: post)))
            .GroupBy(pair => pair.Tag, StringComparer.OrdinalIgnoreCase)
            .Select(group => new TagInfo(
                Name: group.Key,
                Slug: StropSlug.Slugify(group.Key),
                PostCount: group.Count(),
                PostSlugs: group.Select(x => x.Post.Slug).ToList()))
            .OrderByDescending(static t => t.PostCount)
            .ThenBy(static t => t.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return Task.FromResult<IReadOnlyList<TagInfo>>(tags);
    }
}
