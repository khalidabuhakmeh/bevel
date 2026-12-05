using Bevel.Formats;

namespace Bevel.Ecommerce.Data;

public sealed class DataStartup : IBevelDataStartup
{
    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        // Build time: the Markdown processors on Product need IBevelMarkdown. Same method as Program.cs.
        services.AddSiteMarkdown();

        #region formats
        // CSV (photo credits) and TOML (shipping policy). Products stay in Markdown.
        services.AddBevelFormats();
        #endregion formats
    }
}
