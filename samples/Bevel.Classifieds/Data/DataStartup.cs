using Bevel.Formats;

namespace Bevel.Classifieds.Data;

public sealed class DataStartup : IBevelDataStartup
{
    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        // Build time: Markdown processors need IBevelMarkdown. Same helper as Program.cs.
        services.AddSiteMarkdown();
        // TOML (board config) and CSV (neighborhoods). YAML (categories), JSONL (safety tips), and Markdown (listings) are built in.
        services.AddBevelFormats();
    }
}
