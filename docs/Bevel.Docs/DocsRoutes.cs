using Bevel.Docs.Components;
using Bevel.Docs.Data;
using Bevel.Docs.Pages;

namespace Bevel.Docs;

/// <summary>Page routes for the docs site. Routes are root-relative; <c>DocPage.Url</c> mirrors them (trailing slash on output, matching <c>BevelTrailingSlash.Always</c>).</summary>
public static class DocsRoutes
{
    public static WebApplication MapDocsPages(this WebApplication app)
    {
        // #region pages-docs-routes
        // Home: Data/Docs/index.md
        app.MapStatic<HomePage>("/");

        // Section landings (_index.md).
        app.MapStatic<SectionLanding>("/{Section}", (ISiteData data) => data.Docs.Where(static p => p.Kind == DocKind.Section));

        // /section/page and /section/folder-landing share one template (a folder landing's Slug is its folder name), hence one routed component.
        app.MapStatic<DocRoute>("/{Section}/{Slug}", (ISiteData data) => data.Docs.Where(IsTopLevelPageOrFolder));

        // /section/folder/page
        app.MapStatic<DocArticle>("/{Section}/{Folder}/{Slug}", (ISiteData data) => data.Docs.Where(IsNestedPage));

        // #endregion pages-docs-routes
        return app;
    }

    /// <summary>Site-wide endpoints: the 404 page, sitemap and robots.txt.</summary>
    public static WebApplication MapDocsEndpoints(this WebApplication app)
    {
        // #region pages-not-found
        app.MapStatic<NotFoundPage>("/404.html");
        // #endregion pages-not-found
        // Directory pages are served (and canonical) at "/content/" on GitHub Pages, and the sitemap follows BevelOptions.TrailingSlash.
        app.MapSitemap();
        app.MapRobots();
        return app;
    }

    private static bool IsTopLevelPageOrFolder(DocPage p) => p is { Kind: DocKind.Page, Folder: "" } or { Kind: DocKind.Folder };

    private static bool IsNestedPage(DocPage p) => p is { Kind: DocKind.Page, Folder.Length: > 0 };
}
