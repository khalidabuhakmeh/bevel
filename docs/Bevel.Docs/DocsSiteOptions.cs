namespace Bevel.Docs;

/// <summary>Bevel options for the docs site.</summary>
public static class DocsSiteOptions
{
    public static WebApplicationBuilder AddDocsBevel(this WebApplicationBuilder builder)
    {
        // #region deploy-site
        builder.AddBevel(options =>
        {
            options.SiteUrl = "https://getbevel.dev";
            options.TrailingSlash = BevelTrailingSlash.Always;
            options.OutputPath = "../../artifacts/docs-site";
            options.Fingerprinting.Enabled = true;
        });
        // #endregion deploy-site
        builder.Services.Configure<BevelOptions>(options =>
        {
            // JS-imported ES modules, builder assets, and card templates keep stable paths.
            options.Fingerprinting.Exclude.Add("vendor/**");
            options.Fingerprinting.Exclude.Add("js/social-card-builder-core.js");
            options.Fingerprinting.Exclude.Add("js/jsonld-visualizer-core.js");
            options.Fingerprinting.Exclude.Add("social-card-builder/**");
            options.Fingerprinting.Exclude.Add("fonts/social-card-examples/**");
            options.Fingerprinting.Exclude.Add("cards/**");
        });
        return builder;
    }
}
