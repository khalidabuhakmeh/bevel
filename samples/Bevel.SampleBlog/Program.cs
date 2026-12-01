using Bevel.SampleBlog;
using Bevel.SampleBlog.Data;
using Bevel.SampleBlog.Pages;
using Bevel.SampleBlog.Services;

var builder = WebApplication.CreateBuilder(args);

// Render time: <MarkdownContent> needs IBevelMarkdown. DataStartup calls the same method for build time.
builder.Services.AddSiteMarkdown();
builder.Services.AddSingleton<IPostTaxonomy>(sp => new PostTaxonomy(() => sp.GetRequiredService<ISiteData>()));

builder.AddBevel(options =>
{
    options.OutputStyle = BevelOutputStyle.DirectoryIndex;
    // Images next to posts: Data/Posts/<slug>/how-it-works.svg is served and exported at /posts/<slug>/how-it-works.svg.
    // Only these patterns are published, so index.md is never served.
    options.AssetFolders.Add(new("Data/Posts", "/posts", "*.png", "*.jpg", "*.svg", "*.webp"));
    options.LogStats = true; // log what Bevel processed at startup and after an export
    // Development renders pages live; other environments serve the files exported into wwwroot.
    // Override with options.IsDevelopment = true/false.
});

var app = builder.Build();

app.UseStaticFiles();

// Unknown URLs render the Bevel /404.html page and keep the 404 status.
app.UseStatusCodePagesWithReExecute("/404.html");

// Routes for Bevel pages live here, like any Minimal API endpoint. Data has no routes;
// links are derived from these mappings at runtime via ISiteLinks (Links.To<PostPage>(...)).

#region routes
// 1. Single static Razor pages
// Home is a paged collection: page 1 is served at "/", the rest at /page/{PageNumber}.
app.MapStaticPaged<HomePage>("/page/{PageNumber}", (ISiteData data) => data.Posts,
    pageSize: 3, mapFirstPageAtRoot: true);
app.MapStatic<AboutPage>("/about");
app.MapStatic<ReleasesPage>("/releases");
app.MapStatic<NotFoundPage>("/404.html");

// 2. One page per item. The item type comes from the delegate's return type and flows into the page's
//    typed [Parameter]; route tokens bind to item properties.
app.MapStatic<PostPage>("/posts/{Slug}", (ISiteData data) => data.Posts);
app.MapStatic<TagPage>("/tags/{Slug}", (ISiteData data) => data.Posts.Tags);
app.MapStatic<CategoryPage>("/categories/{Slug}", (ISiteData data) => data.Posts.Categories);
app.MapStatic<ArchivePage>("/archive/{Slug}", (ISiteData data) => data.Posts.Archive);

#endregion routes

// 3. Non-HTML static endpoints using Minimal API style input -> output handlers
app.MapStatic("/rss.xml", (ISiteData data, ISiteLinks links) =>
    BevelResults.Xml(SyndicationBuilder.BuildRss(data.Site, data.Posts, links)));

app.MapStatic("/sitemap.xml",
    async (ISiteData data, ISiteLinks links, BevelEndpointRegistry registry, IServiceProvider sp) =>
        BevelResults.Xml(SyndicationBuilder.BuildSitemap(data.Site.BaseUrl, links, await registry.GetRoutesAsync(sp))));

#region search-index
app.MapStatic("/search-index.json", (ISiteData data, ISiteLinks links) =>
    BevelResults.Json(data.Posts.Select(p => new
    {
        p.Slug,
        p.Title,
        p.Summary,
        p.Excerpt,
        p.Date,
        p.Tags,
        p.Category,
        Author = p.Author.Name,
        Url = links.To(p)
    })));
#endregion search-index

// 4. Hybrid dynamic ASP.NET Core endpoint co-existing seamlessly with static routes
app.MapGet("/api/search", (string? q, ISiteData data, ISiteLinks links) =>
{
    var query = q?.Trim();
    var matches = string.IsNullOrEmpty(query)
        ? data.Posts
        : data.Posts.Where(p =>
            p.Title.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            p.Summary.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            p.Tags.Any(t => t.Contains(query, StringComparison.OrdinalIgnoreCase)));

    return Results.Ok(matches.Select(p => new
    {
        p.Slug,
        p.Title,
        p.Summary,
        p.Date,
        Url = links.To(p)
    }));
});

app.Run();
