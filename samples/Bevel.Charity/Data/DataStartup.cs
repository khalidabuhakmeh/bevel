using Bevel.Formats;

namespace Bevel.Charity.Data;

public sealed class DataStartup : IBevelDataStartup
{
    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddSiteMarkdown();
        services.AddBevelFormats();
    }
}
