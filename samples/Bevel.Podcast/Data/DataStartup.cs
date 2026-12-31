using Bevel.Formats;

namespace Bevel.Podcast.Data;

public sealed class DataStartup : IBevelDataStartup
{
    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        // Build time: Markdown processors need IBevelMarkdown. Same helper as Program.cs.
        services.AddSiteMarkdown();
        // TOML (seasons) and CSV (sponsors). YAML (show, guests) and Markdown (episodes) are built in.
        services.AddBevelFormats();
    }
}
