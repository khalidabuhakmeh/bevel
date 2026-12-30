using Bevel.Formats;

namespace Bevel.Resume.Data;

public sealed class DataStartup : IBevelDataStartup
{
    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        // Build time: Markdown processors need IBevelMarkdown. Same helper as Program.cs.
        services.AddSiteMarkdown();
        // CSV (skills matrix) and TOML (endorsements). JSONL (talks) and YAML (profile) are built into Bevel.
        services.AddBevelFormats();
    }
}
