using Bevel.Formats;

namespace Bevel.Dealer.Data;

public sealed class DataStartup : IBevelDataStartup
{
    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        // Build time: Markdown processors need IBevelMarkdown. Same helper as Program.cs.
        services.AddSiteMarkdown();
        // TOML (showroom config) and CSV (multi-point inspection rows).
        services.AddBevelFormats();
    }
}
