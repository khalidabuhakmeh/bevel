using Bevel.SampleBlog.Data;

namespace Bevel.SampleBlog.Services;

/// <summary>
///     Which archive month, category and tags a post belongs to, for the links on every post card and page. Built once
///     from the grouped datasets and keyed by slug, so a lookup is a dictionary hit instead of a scan over every group
///     with record equality (which compares the whole Markdown body whenever two instances differ). Lives outside
///     <c>Data/</c> because it uses the generated <c>ISiteData</c>, which the build-time data step cannot see.
/// </summary>
public interface IPostTaxonomy
{
    BlogPostGroups.Archive ArchiveOf(BlogPost post);

    BlogPostGroups.Category CategoryOf(BlogPost post);

    /// <summary>The post's tag groups, in the order of <c>Data.Posts.Tags</c>.</summary>
    IReadOnlyList<BlogPostGroups.Tag> TagsOf(BlogPost post);
}

internal sealed class PostTaxonomy(Func<ISiteData> data) : IPostTaxonomy
{
    private readonly Lazy<Index> _index = new(() => Index.Build(data()), LazyThreadSafetyMode.ExecutionAndPublication);

    public BlogPostGroups.Archive ArchiveOf(BlogPost post)
    {
        return _index.Value.Archive.TryGetValue(post.Slug, out var group)
            ? group
            : throw new InvalidOperationException($"Post '{post.Slug}' is not in any archive month.");
    }

    public BlogPostGroups.Category CategoryOf(BlogPost post)
    {
        return _index.Value.Category.TryGetValue(post.Slug, out var group)
            ? group
            : throw new InvalidOperationException($"Post '{post.Slug}' is not in any category.");
    }

    public IReadOnlyList<BlogPostGroups.Tag> TagsOf(BlogPost post)
    {
        return _index.Value.Tags.TryGetValue(post.Slug, out var groups) ? groups : [];
    }

    private sealed class Index
    {
        public readonly Dictionary<string, BlogPostGroups.Archive> Archive = new(StringComparer.Ordinal);
        public readonly Dictionary<string, BlogPostGroups.Category> Category = new(StringComparer.Ordinal);
        public readonly Dictionary<string, List<BlogPostGroups.Tag>> Tags = new(StringComparer.Ordinal);

        public static Index Build(ISiteData data)
        {
            var index = new Index();
            foreach (var group in data.Posts.Archive)
                foreach (var post in group.Items)
                    index.Archive.TryAdd(post.Slug, group); // first group wins, like First(...)
            foreach (var group in data.Posts.Categories)
                foreach (var post in group.Items)
                    index.Category.TryAdd(post.Slug, group);
            foreach (var group in data.Posts.Tags)
                foreach (var post in group.Items)
                {
                    if (!index.Tags.TryGetValue(post.Slug, out var list)) index.Tags[post.Slug] = list = [];
                    list.Add(group);
                }

            return index;
        }
    }
}
