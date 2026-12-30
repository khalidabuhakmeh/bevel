using Bevel.Formats;

namespace Bevel.Band.Data;

public sealed class DataStartup : IBevelDataStartup
{
    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        // Build time: Markdown processors need IBevelMarkdown. Same helper as Program.cs.
        services.AddSiteMarkdown();
        // TOML (band profile) and CSV (tour dates). YAML (merch), JSONL (press), and Markdown (releases) are built in.
        services.AddBevelFormats();
    }
}
