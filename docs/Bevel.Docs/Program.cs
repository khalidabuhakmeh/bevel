using Bevel.Docs;
using Bevel.Docs.Components;
using Bevel.Docs.Data;
using Bevel.Docs.Pages;

var builder = WebApplication.CreateBuilder(args);

builder.AddBevel(options =>
{
    // Production export is hosted at https://khalidabuhakmeh.github.io/bevel/; `dotnet watch` serves at "/".
    options.PathBase = builder.Environment.IsDevelopment() ? "" : "/bevel";
    // Keep the source wwwroot clean: export (and copied static assets) go to artifacts/docs-site.
    options.SiteUrl = "https://khalidabuhakmeh.github.io"; // origin only; canonical/OG/sitemap URLs add PathBase
    options.RewriteHtmlLinks = true; // Markdown links like /content/ become /bevel/content/ in the export
    options.OutputPath = "../../artifacts/docs-site";
});

var app = builder.Build();

app.UseStaticFiles();

// Dev-only fixture pages live in ./dev (outside wwwroot so the export does not copy them). Served at /dev/ under `dotnet watch`.
if (app.Environment.IsDevelopment() && Directory.Exists(Path.Combine(app.Environment.ContentRootPath, "dev")))
{
    app.UseStaticFiles(new StaticFileOptions
    {
        FileProvider =
            new Microsoft.Extensions.FileProviders.PhysicalFileProvider(Path.Combine(app.Environment.ContentRootPath,
                "dev")),
        RequestPath = "/dev",
    });
}

// Home: Data/Docs/index.md
app.MapStatic<HomePage>("/");

// Landings (_index.md) and pages. Routes are root-relative; DocPage.Url mirrors them (trailing slash on output).
app.MapStatic<SectionLanding>("/{Section}", (ISiteData data) => data.Docs.Where(static p => p.Kind == DocKind.Section));
// /section/page and /section/folder-landing share one template (a folder landing's Slug is its folder name), hence one routed component.
app.MapStatic<DocRoute>("/{Section}/{Slug}",
    (ISiteData data) =>
        data.Docs.Where(static p => p is { Kind: DocKind.Page, Folder: "" } or { Kind: DocKind.Folder }));
app.MapStatic<DocArticle>("/{Section}/{Folder}/{Slug}",
    (ISiteData data) => data.Docs.Where(static p => p is { Kind: DocKind.Page, Folder.Length: > 0 }));

app.MapStatic<NotFoundPage>("/404.html");
// Directory pages are served (and canonical) at "/content/" on GitHub Pages, so the sitemap lists trailing-slash URLs.
app.MapSitemap(trailingSlash: true);
app.MapRobots();

app.Run();
