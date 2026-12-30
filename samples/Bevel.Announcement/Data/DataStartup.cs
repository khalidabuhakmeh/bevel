using Bevel.Formats;

namespace Bevel.Announcement.Data;

public sealed class DataStartup : IBevelDataStartup
{
    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        // Build time: Markdown processors need IBevelMarkdown. Same helper as Program.cs.
        services.AddSiteMarkdown();
        // TOML (lodging) and CSV (schedule, registry). YAML (wedding), JSONL (FAQ), and Markdown (story) are built in.
        services.AddBevelFormats();
    }
}
