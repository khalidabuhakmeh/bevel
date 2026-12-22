namespace Bevel.Docs.Data;

/// <summary>
///     Publish-date and draft gating for blog posts. Production exports and feeds include only non-draft posts whose
///     <see cref="BlogPost.Date" /> is on or before today (UTC). Development previews include upcoming scheduled posts
///     so authors can review them locally before their publish date.
/// </summary>
public static class BlogVisibility
{
    public static DateOnly TodayUtc() => DateOnly.FromDateTime(DateTime.UtcNow);

    public static bool IsPublished(BlogPost post, DateOnly? todayUtc = null)
        => !post.Draft && post.Date <= (todayUtc ?? TodayUtc());

    public static bool IsScheduled(BlogPost post, DateOnly? todayUtc = null)
        => !post.Draft && post.Date > (todayUtc ?? TodayUtc());

    public static IReadOnlyList<BlogPost> Visible(IEnumerable<BlogPost> posts, bool includeUpcoming,
        DateOnly? todayUtc = null)
    {
        var today = todayUtc ?? TodayUtc();
        var filtered = includeUpcoming
            ? posts
            : posts.Where(p => IsPublished(p, today));

        return filtered
            .OrderByDescending(static p => p.Date)
            .ThenBy(static p => p.Title, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    ///     Computes older/newer neighbors within the currently visible list (sorted newest-first).
    ///     Returns <c>(Older, Newer)</c> so links never point to unpublished or scheduled posts in production.
    /// </summary>
    public static (DocLink? Older, DocLink? Newer) Neighbors(IReadOnlyList<BlogPost> visiblePosts, BlogPost current)
    {
        var index = -1;
        for (var i = 0; i < visiblePosts.Count; i++)
        {
            if (string.Equals(visiblePosts[i].Slug, current.Slug, StringComparison.OrdinalIgnoreCase))
            {
                index = i;
                break;
            }
        }

        if (index < 0) return (null, null);

        var newer = index > 0
            ? new DocLink(visiblePosts[index - 1].Title, visiblePosts[index - 1].Url)
            : null;
        var older = index + 1 < visiblePosts.Count
            ? new DocLink(visiblePosts[index + 1].Title, visiblePosts[index + 1].Url)
            : null;

        return (older, newer);
    }
}
