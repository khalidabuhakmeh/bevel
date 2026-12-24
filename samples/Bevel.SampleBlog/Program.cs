using Bevel.SampleBlog;
using Bevel.SampleBlog.Data;
using Bevel.SampleBlog.Pages;
using Bevel.SampleBlog.Services;
using Bevel.Editor;
using Bevel.Images;
using Bevel.Minify;
using Bevel.Pagefind;
using Bevel.SocialCards;
using Bevel.StructuredData;

var builder = WebApplication.CreateBuilder(args);

#region markdown-register
// Render time: <MarkdownContent> needs IBevelMarkdown. DataStartup calls the same method for build time.
builder.Services.AddSiteMarkdown();
#endregion markdown-register
builder.Services.AddSingleton<IPostTaxonomy>(sp => new PostTaxonomy(
    () => sp.GetRequiredService<ISiteData>(),
    sp.GetService<IBevelDataChangeNotifier>()));

// Social cards: Open Graph / Twitter share images generated at export time (cards/*.png).
builder.Services.AddBevelSocialCards(o =>
{
    o.Style = SocialCardStyles.Mesh;
    o.SiteName = "The Bevel Dispatch";
});

#region images
// Images: <BevelImage> renders responsive WebP variants, encoded at export time (cached under obj/bevel-images).
builder.Services.AddBevelImages();
#endregion images

#region pagefind
// Pagefind: indexes the exported HTML at export time (downloads the pagefind binary on first use).
// Set "Pagefind:Enabled" to false (appsettings or env var Pagefind__Enabled=false) to skip it, e.g. offline or in tests.
builder.Services.AddBevelPagefind(o =>
    o.Enabled = !string.Equals(builder.Configuration["Pagefind:Enabled"], "false", StringComparison.OrdinalIgnoreCase));
#endregion pagefind

#region structured-data
// JSON-LD (schema.org) per page: WebSite on every page, BlogPosting + BreadcrumbList on posts.
// No Organization is configured: the sample has no publisher data to describe.
builder.Services.AddBevelStructuredData(o =>
{
    o.SiteName = "The Bevel Dispatch";
    o.Language = "en";
});
#endregion structured-data

#region minify
// Minify: HTML pages, plus CSS from Styles/ served at /css (minified in Production and on export, as written in Development).
// The source lives outside wwwroot so the export can write the minified file there without overwriting it.
builder.Services.AddBevelMinify();
#endregion minify

builder.Services.AddBevelEditor();

builder.AddBevel(options =>
{
    options.SiteUrl = "https://bevel-dispatch.example.dev"; // origin only; og:image must be absolute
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

app.MapMinifiedAssets("Styles", "/css", "**/*.css");

// Unknown URLs render the Bevel /404.html page and keep the 404 status.
#region pages-status-codes
app.UseStatusCodePagesWithReExecute("/404.html");
#endregion pages-status-codes

// Routes for Bevel pages live here, like any Minimal API endpoint. Data has no routes;
// links are derived from these mappings at runtime via ISiteLinks (Links.To<PostPage>(...)).

#region routes
// 1. Single static Razor pages
// Home is a paged collection: page 1 is served at "/", the rest at /page/{PageNumber}.
#region pages-paged-route
app.MapStaticPaged<HomePage>("/page/{PageNumber}", (ISiteData data) => data.Posts,
    pageSize: 3, mapFirstPageAtRoot: true);
#endregion pages-paged-route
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

#region social-cards
// One card per post (title, summary, date, tags + category). Taxonomy, archive and index pages share /cards/home.png.
app.MapSocialCards<BlogPost>("/cards/{Slug}.png", (ISiteData data) => data.Posts,
    post => new SocialCardData
    {
        Title = post.Title,
        Description = post.Summary,
        Date = post.Date.ToDateTime(TimeOnly.MinValue),
        Tags = [.. new[] { post.Category }.Concat(post.Tags).Distinct(StringComparer.OrdinalIgnoreCase)]
    });
app.MapSocialCard("/cards/home.png", sp =>
{
    var site = sp.GetRequiredService<ISiteData>().Site;
    return new SocialCardData { Title = site.Title, Description = site.Subtitle };
});
#endregion social-cards

// 3. Non-HTML static endpoints using Minimal API style input -> output handlers
app.MapRssFeed("/rss.xml", sp =>
{
    var data = sp.GetRequiredService<ISiteData>();
    var links = sp.GetRequiredService<ISiteLinks>();
    return new BevelFeed(data.Site.Title, data.Posts.Select(post => new BevelFeedItem(links.To(post), post.Title)
    {
        Published = new DateTimeOffset(post.Date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc)),
        Summary = string.IsNullOrWhiteSpace(post.Summary) ? post.Excerpt : post.Summary
    }))
    {
        Description = data.Site.Description
    };
});

// Sitemap: core MapSitemap lists exported pages (skips /404.html and non-page routes) using BevelOptions.SiteUrl.
app.MapSitemap();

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
