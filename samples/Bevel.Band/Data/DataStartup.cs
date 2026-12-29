using Bevel.Formats;

namespace Bevel.Band.Data;

public sealed class DataStartup : IBevelDataStartup
{
    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddSiteMarkdown();
        services.AddBevelFormats();
    }
}
