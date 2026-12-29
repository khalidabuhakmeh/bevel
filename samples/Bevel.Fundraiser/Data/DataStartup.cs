using Bevel.Formats;

namespace Bevel.Fundraiser.Data;

public sealed class DataStartup : IBevelDataStartup
{
    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddSiteMarkdown();
        services.AddBevelFormats();
    }
}
