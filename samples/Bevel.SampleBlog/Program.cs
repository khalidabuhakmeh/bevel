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
builder.Services.AddBevelSocialCards((options, sp) =>
{
    options.Style = SocialCardStyles.Mesh;
    options.SiteName = sp.GetRequiredService<ISiteData>().Site.Title;
});

// Images: <BevelImage> renders responsive WebP variants, encoded at export time (cached under obj/bevel-images).
builder.Services.AddBevelImages();

#region pagefind
// Pagefind indexes the exported HTML at export time (downloads the pagefind binary on first use).
builder.Services.AddBevelPagefind();
#endregion pagefind

#region structured-data
// JSON-LD (schema.org) per page: WebSite on every page, BlogPosting + BreadcrumbList on posts.
builder.Services.AddBevelStructuredData((options, sp) =>
{
    options.SiteName = sp.GetRequiredService<ISiteData>().Site.Title;
    options.Language = "en";
});
#endregion structured-data

// Minify HTML and compile Styles/site.css into /css/site.css outside Development.
builder.Services.AddBevelMinify();

builder.Services.AddBevelEditor();

builder.AddBevel(options =>
{
    options.SiteUrl = "https://bevel-dispatch.example.dev"; // origin only; og:image must be absolute
    options.OutputStyle = BevelOutputStyle.DirectoryIndex;
    // Publish images next to posts without exposing index.md.
    options.AssetFolders.Add(new("Data/Posts", "/posts", "*.png", "*.jpg", "*.svg", "*.webp"));
    options.LogStats = true;
});

var app = builder.Build();

app.UseStaticFiles();
app.MapMinifiedAssets("Styles", "/css", "**/*.css");

// Unknown URLs render the Bevel /404.html page and keep the 404 status.
#region pages-status-codes
app.UseStatusCodePagesWithReExecute("/404.html");
#endregion pages-status-codes

// Pages
#region routes
// Home is paged: page 1 serves at "/", the rest at /page/{PageNumber}.
#region pages-paged-route
app.MapStaticPaged<HomePage>("/page/{PageNumber}", (ISiteData data) => data.Posts,
    pageSize: 3, mapFirstPageAtRoot: true);
#endregion pages-paged-route
app.MapStatic<AboutPage>("/about");
app.MapStatic<ReleasesPage>("/releases");
app.MapStatic<NotFoundPage>("/404.html");

// One page per item: route tokens bind to item properties.
app.MapStatic<PostPage>("/posts/{Slug}", (ISiteData data) => data.Posts);
app.MapStatic<TagPage>("/tags/{Slug}", (ISiteData data) => data.Posts.Tags);
app.MapStatic<CategoryPage>("/categories/{Slug}", (ISiteData data) => data.Posts.Categories);
app.MapStatic<ArchivePage>("/archive/{Slug}", (ISiteData data) => data.Posts.Archive);
#endregion routes

// Social cards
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

// Data, feeds & SEO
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

// Hybrid live endpoint co-existing with static routes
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
