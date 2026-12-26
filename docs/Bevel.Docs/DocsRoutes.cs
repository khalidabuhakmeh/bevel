using Bevel.Docs.Components;
using Bevel.Docs.Data;
using Bevel.Docs.Pages;
using Bevel.Feeds;

namespace Bevel.Docs;

/// <summary>Page routes for the docs site. Routes are root-relative; <c>DocPage.Url</c> mirrors them (trailing slash on output, matching <c>BevelTrailingSlash.Always</c>).</summary>
public static class DocsRoutes
{
    public static WebApplication MapDocsPages(this WebApplication app)
    {
        // #region pages-docs-routes
        // Home: Data/Docs/index.md
        app.MapStatic<HomePage>("/");

        // Services & consulting landing page.
        app.MapStatic<ServicesPage>("/services");

        // Blog: Data/Blog/*.md (future-dated and draft posts are hidden in Production/export, visible in Development).
        var includeUpcoming = app.Environment.IsDevelopment();
        app.MapStatic<BlogIndexPage>("/blog");
        app.MapStatic<BlogPostPage>("/blog/{Slug}", (ISiteData data) => BlogVisibility.Visible(data.Blog, includeUpcoming));

        // Section landings (_index.md).
        app.MapStatic<SectionLanding>("/{Section}", (ISiteData data) => data.Docs.Where(static p => p.Kind == DocKind.Section));

        // Moved stub pages stay exported and reachable (noindex, follow), but are excluded from sitemap.xml.
        app.MapStatic("/get-started/install", (ISiteData data) =>
                BevelResults.Razor<DocRoute>(new { Doc = data.Docs.First(static p => p.Url == "/get-started/install/") }))
            .ExcludeFromSitemap();
        app.MapStatic("/extensions/bevel-structureddata/why", (ISiteData data) =>
                BevelResults.Razor<DocArticle>(new { Doc = data.Docs.First(static p => p.Url == "/extensions/bevel-structureddata/why/") }))
            .ExcludeFromSitemap();

        // /section/page and /section/folder-landing share one template (a folder landing's Slug is its folder name), hence one routed component.
        app.MapStatic<DocRoute>("/{Section}/{Slug}", (ISiteData data) => data.Docs.Where(static p => IsTopLevelPageOrFolder(p) && !p.NoIndex));

        // /section/folder/page
        app.MapStatic<DocArticle>("/{Section}/{Folder}/{Slug}", (ISiteData data) => data.Docs.Where(static p => IsNestedPage(p) && !p.NoIndex));

        // #endregion pages-docs-routes
        return app;
    }

    /// <summary>Site-wide endpoints: the 404 page, blog feeds, sitemap and robots.txt.</summary>
    public static WebApplication MapDocsEndpoints(this WebApplication app)
    {
        // #region pages-not-found
        app.MapStatic<NotFoundPage>("/404.html");
        // #endregion pages-not-found

        var includeUpcoming = app.Environment.IsDevelopment();
        app.MapRssFeed("/blog/rss.xml", sp => BuildBlogFeed(sp, includeUpcoming));
        app.MapAtomFeed("/blog/atom.xml", sp => BuildBlogFeed(sp, includeUpcoming));

        // Directory pages are served (and canonical) at "/content/" on GitHub Pages, and the sitemap follows BevelOptions.TrailingSlash.
        var defaultLastModified = new Lazy<DateTimeOffset?>(() =>
        {
            var data = app.Services.GetRequiredService<ISiteData>();
            var homeDate = data.Docs.FirstOrDefault(static p => p.Kind == DocKind.Home) is { } home
                ? home.Modified ?? home.Published
                : null;
            var latestPostDate = BlogVisibility.Visible(data.Blog, includeUpcoming)
                .Select(static p => (DateTimeOffset?)p.ModifiedUtc)
                .DefaultIfEmpty()
                .Max();
            return homeDate is not null && latestPostDate is not null
                ? (homeDate >= latestPostDate ? homeDate : latestPostDate)
                : homeDate ?? latestPostDate;
        });
        app.MapSitemap(lastModified: item => item switch
        {
            DocPage doc => doc.Modified ?? doc.Published,
            BlogPost post => post.ModifiedUtc,
            _ => defaultLastModified.Value,
        });
        app.MapRobots(robots => robots
            .Comment("General search engines and crawlers")
            .AllowAll()
            .Comment("AI search and assistant crawlers (allowed so docs stay discoverable in AI answers)")
            .AllowAll("OAI-SearchBot", "ChatGPT-User", "Claude-SearchBot", "Claude-User", "PerplexityBot", "Perplexity-User")
            .Comment("AI model training crawlers")
            .DisallowAll("GPTBot", "ClaudeBot", "Google-Extended", "Applebot-Extended", "CCBot"));
        return app;
    }

    private static BevelFeed BuildBlogFeed(IServiceProvider sp, bool includeUpcoming)
    {
        var data = sp.GetRequiredService<ISiteData>();
        var links = sp.GetRequiredService<ISiteLinks>();
        var posts = BlogVisibility.Visible(data.Blog, includeUpcoming);

        return new BevelFeed(
            "Bevel Blog",
            posts.Select(post => new BevelFeedItem(links.Asset(post.Url), post.Title)
            {
                Published = post.PublishedUtc,
                Updated = post.ModifiedUtc,
                Summary = post.Description.Replace("`", "").Replace("**", ""),
                Authors = [new BevelFeedAuthor(post.AuthorName)],
                Categories = post.TagList,
            }))
        {
            Description = "Articles, guides, and updates on building static sites with ASP.NET Core and Bevel.",
            Link = links.Asset("/blog/"),
            Language = "en",
        };
    }

    private static bool IsTopLevelPageOrFolder(DocPage p) => p is { Kind: DocKind.Page, Folder: "" } or { Kind: DocKind.Folder };

    private static bool IsNestedPage(DocPage p) => p is { Kind: DocKind.Page, Folder.Length: > 0 };
}
