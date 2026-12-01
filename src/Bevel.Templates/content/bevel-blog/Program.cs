using BevelSite;
using BevelSite.Data;
using BevelSite.Pages;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSiteMarkdown();

builder.AddBevel(options =>
{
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

// Non-HTML static endpoints.
app.MapStatic("/rss.xml", (ISiteData data, ISiteLinks links) =>
    BevelResults.Xml(SyndicationBuilder.BuildRss(data.Site, data.Posts, links)));

app.MapStatic("/sitemap.xml", async (ISiteData data, ISiteLinks links, BevelEndpointRegistry registry, IServiceProvider sp) =>
    BevelResults.Xml(SyndicationBuilder.BuildSitemap(data.Site.BaseUrl, links, await registry.GetRoutesAsync(sp))));

app.Run();
