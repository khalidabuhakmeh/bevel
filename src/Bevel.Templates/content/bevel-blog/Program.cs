using BevelSite;
using BevelSite.Data;
using BevelSite.Pages;
//#if (socialCards)
using Bevel.SocialCards;
//#endif

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSiteMarkdown();

//#if (socialCards)
// Social cards: Open Graph / Twitter share images, generated at export time as /cards/*.png.
// Pick another look with SocialCardStyles.* (Gradient, Mesh, Blueprint, Geometric, MinimalDark, Bevel).
builder.Services.AddBevelSocialCards(o =>
{
    o.Style = SocialCardStyles.MinimalLight;
    o.SiteName = "My Bevel Blog";
});

//#endif
builder.AddBevel(options =>
{
//#if (socialCards)
    // Origin only: og:image must be an absolute URL, so this is required for share previews to work.
    options.SiteUrl = "https://example.com";
//#endif
    options.OutputStyle = BevelOutputStyle.DirectoryIndex;
    // Images next to posts: Data/Posts/<slug>/diagram.svg is served and exported at /posts/<slug>/diagram.svg.
    // Only these patterns are published, so index.md is never served.
    options.AssetFolders.Add(new("Data/Posts", "/posts", "*.png", "*.jpg", "*.svg", "*.webp"));
//#if (hasBasePath)
    // Hosted under a sub-path: links and assets get this prefix.
    options.PathBase = "BEVEL_BASE_PATH";
//#endif
});

var app = builder.Build();

app.UseStaticFiles();

// Unknown URLs render the Bevel /404.html page and keep the 404 status.
app.UseStatusCodePagesWithReExecute("/404.html");

// Home is a paged collection: page 1 is served at "/", the rest at /page/{PageNumber}.
app.MapStaticPaged<HomePage>("/page/{PageNumber}", (ISiteData data) => data.Posts,
    pageSize: 5, mapFirstPageAtRoot: true);
app.MapStatic<AboutPage>("/about");
app.MapStatic<NotFoundPage>("/404.html");

// One page per post. The item type comes from the delegate's return type and flows into the page's typed [Parameter];
// route tokens bind to item properties.
app.MapStatic<PostPage>("/posts/{Slug}", (ISiteData data) => data.Posts);

//#if (socialCards)
// One card per post, built from its front matter. The home and paged index pages share /cards/home.png.
app.MapSocialCards<BlogPost>("/cards/{Slug}.png", (ISiteData data) => data.Posts,
    post => new SocialCardData { Title = post.Title, Description = post.Summary, Date = post.Date.ToDateTime(TimeOnly.MinValue), Tags = post.Tags });
app.MapSocialCard("/cards/home.png", sp =>
{
    var site = sp.GetRequiredService<ISiteData>().Site;
    return new SocialCardData { Title = site.Title, Description = site.Description };
});

//#endif
// Non-HTML static endpoints.
app.MapStatic("/rss.xml", (ISiteData data, ISiteLinks links) =>
    BevelResults.Xml(SyndicationBuilder.BuildRss(data.Site, data.Posts, links)));

app.MapStatic("/sitemap.xml", async (ISiteData data, ISiteLinks links, BevelEndpointRegistry registry, IServiceProvider sp) =>
    BevelResults.Xml(SyndicationBuilder.BuildSitemap(data.Site.BaseUrl, links, await registry.GetRoutesAsync(sp))));

app.Run();
