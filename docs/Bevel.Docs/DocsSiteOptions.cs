namespace Bevel.Docs;

/// <summary>Bevel options for the docs site.</summary>
public static class DocsSiteOptions
{
    public static WebApplicationBuilder AddDocsBevel(this WebApplicationBuilder builder)
    {
        // #region deploy-site
        builder.AddBevel(options =>
        {
            // Production export is hosted at https://getbevel.dev/; `dotnet watch` serves locally at "/".
            options.SiteUrl = "https://getbevel.dev";
            options.TrailingSlash = BevelTrailingSlash.Always; // directory pages canonical at "/content/" (GitHub Pages)
            // Keep the source wwwroot clean: export (and copied static assets) go to artifacts/docs-site.
            options.OutputPath = "../../artifacts/docs-site";
        });
        // #endregion deploy-site
        return builder;
    }
}
