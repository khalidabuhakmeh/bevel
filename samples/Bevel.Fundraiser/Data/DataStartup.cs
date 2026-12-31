using Bevel.Formats;

namespace Bevel.Fundraiser.Data;

public sealed class DataStartup : IBevelDataStartup
{
    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        // Build time: Markdown processors need IBevelMarkdown. Same helper as Program.cs.
        services.AddSiteMarkdown();
        // TOML (campaign) and CSV (backers, budget). YAML (tiers, milestones), JSONL (FAQ), and Markdown (updates) are built in.
        services.AddBevelFormats();
    }
}
