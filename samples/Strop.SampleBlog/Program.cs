using Strop;
using Strop.SampleBlog;
using Strop.SampleBlog.Data;
using Strop.SampleBlog.Pages;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddBlogServices(builder.Configuration);

builder.AddStrop(options =>
{
    options.OutputStyle = StropOutputStyle.DirectoryIndex;
    // Development renders pages live; other environments serve the files exported into wwwroot.
    // Override with options.IsDevelopment = true/false.
});

var app = builder.Build();

app.UseStaticFiles();

// Unknown URLs render the Strop /404.html page and keep the 404 status.
app.UseStatusCodePagesWithReExecute("/404.html");

// Routes for Strop pages live here, like any Minimal API endpoint. Data has no routes;
// links are derived from these mappings at runtime via ISiteLinks (Links.To<PostPage>(...)).

// 1. Single static Razor pages
app.MapStatic<HomePage>("/");
app.MapStatic<AboutPage>("/about");
app.MapStatic<NotFoundPage>("/404.html");

// 2. One page per item. The item type comes from the delegate's return type and flows into the page's
//    typed [Parameter]; route tokens bind to item properties.
app.MapStatic<PostPage>("/posts/{Slug}", (ISiteData data) => data.Posts);
app.MapStatic<TagPage>("/tags/{Slug}", (ISiteData data) => data.Posts.Tags);
app.MapStatic<CategoryPage>("/categories/{Slug}", (ISiteData data) => data.Posts.Categories);
app.MapStatic<ArchivePage>("/archive/{Slug}", (ISiteData data) => data.Posts.Archive);

// 3. Non-HTML static endpoints using Minimal API style input -> output handlers
app.MapStatic("/rss.xml", (ISiteData data, ISiteLinks links) =>
    StropResults.Xml(SyndicationBuilder.BuildRss(data.Site, data.Posts, links)));

app.MapStatic("/sitemap.xml", async (ISiteData data, StropEndpointRegistry registry, IServiceProvider sp) =>
    StropResults.Xml(SyndicationBuilder.BuildSitemap(data.Site.BaseUrl, await registry.GetAllRoutesAsync(sp))));

app.MapStatic("/search-index.json", (ISiteData data, ISiteLinks links) =>
    StropResults.Json(data.Posts.Select(p => new
    {
        p.Slug,
        p.Title,
        p.Summary,
        p.Date,
        p.Tags,
        p.Category,
        Author = p.Author.Name,
        Url = links.To(p)
    })));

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
