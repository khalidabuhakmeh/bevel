using Bevel.Formats;

namespace Bevel.Podcast.Data;

public sealed class DataStartup : IBevelDataStartup
{
    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddSiteMarkdown();
        // TOML (seasons) and CSV (sponsors). YAML (show, guests) and Markdown (episodes) are built in.
        services.AddBevelFormats();
    }
}
