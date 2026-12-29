using Bevel.Formats;

namespace Bevel.Dealer.Data;

public sealed class DataStartup : IBevelDataStartup
{
    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddSiteMarkdown();
        // TOML (showroom config) and CSV (multi-point inspection rows).
        services.AddBevelFormats();
    }
}
