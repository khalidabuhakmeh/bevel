namespace Bevel.Docs;

/// <summary>Bevel options for the docs site.</summary>
public static class DocsSiteOptions
{
    public static WebApplicationBuilder AddDocsBevel(this WebApplicationBuilder builder)
    {
        // #region deploy-pathbase
        builder.AddBevel(options =>
        {
            // Production export is hosted at https://khalidabuhakmeh.github.io/bevel/; `dotnet watch` serves at "/".
            options.PathBase = builder.Environment.IsDevelopment() ? "" : "/bevel";
            options.SiteUrl = "https://khalidabuhakmeh.github.io"; // origin only; canonical/OG/sitemap URLs add PathBase
            options.RewriteHtmlLinks = true; // Markdown links like /content/ become /bevel/content/ in the export
            options.TrailingSlash = BevelTrailingSlash.Always; // directory pages canonical at "/content/" (GitHub Pages)
            // Keep the source wwwroot clean: export (and copied static assets) go to artifacts/docs-site.
            options.OutputPath = "../../artifacts/docs-site";
        });
        // #endregion deploy-pathbase
        return builder;
    }
}
