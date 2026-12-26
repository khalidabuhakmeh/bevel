using Bevel.Docs;
using Bevel.Editor;
using Bevel.Images;
using Bevel.Markdown;
using Bevel.Minify;
using Bevel.Pagefind;
using Bevel.StructuredData;

// Services: Bevel, social cards, Pagefind (indexes the export; serves the last index in Development).
var builder = WebApplication.CreateBuilder(args);
builder.AddDocsBevel();
// Markdown components: the registry scans this (entry) assembly for [MarkdownComponent] types, which MarkdownComponentSlot renders.
builder.Services.AddBevelMarkdown();
builder.Services.AddDocsSocialCards();
builder.Services.AddBevelStructuredData(o =>
{
  o.SiteName = "Bevel docs";
  // Same text as the home page's front-matter description (Data/Docs/index.md), plain text as SeoHead.Description renders it.
  o.SiteDescription = "Build static sites with ASP.NET Core. Bevel turns your files into typed data and renders Razor pages at build time.";
  o.OrganizationName = "Bevel";
  o.OrganizationUrl = "https://getbevel.dev/";
  o.OrganizationSameAs = ["https://github.com/khalidabuhakmeh/bevel"];
  // Google wants a crawlable raster logo of at least 112x112; rendered from img/bevel-gem.svg.
  o.OrganizationLogo = "/img/bevel-logo-512.png";
  o.Language = "en";
  // No ImageResolver: the home/section pages share a card route that SocialCardUrls.ForItem can't express, so SeoHead sets ArticleNode.Images itself.
});
builder.Services.AddBevelPagefind(o => o.ForceLanguage = "en");
builder.Services.AddBevelMinify();
builder.Services.AddBevelEditor();
// Images: <Screenshot>, the Showcase extension and the social-card builder preview render their PNG sources as responsive WebP. Variants are
// encoded into obj/bevel-images and written only to the export (artifacts/docs-site); in Development a middleware serves them. The PNGs in
// wwwroot/img stay the sources and fallbacks.
builder.Services.AddBevelImages(o =>
{
  // The article column is 640px (--measure), so 1280 is its 2x width; 1920 covers 3x phones and wide figures. 480/800 serve small viewports.
  o.Widths = [480, 800, 1280, 1920];
  o.Quality = 85;
  o.Sizes = "(min-width: 768px) 640px, calc(100vw - 2rem)";
});

// Pipeline.
var app = builder.Build();
app.UseBevelAssetCaching();
app.UseStaticFiles();

// Routes: pages, social cards, sitemap and robots.
app.MapDocsPages();
app.MapDocsSocialCards();
app.MapDocsEndpoints();

app.Run();
