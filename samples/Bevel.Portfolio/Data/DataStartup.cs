using Bevel.Formats;

namespace Bevel.Portfolio.Data;

public sealed class DataStartup : IBevelDataStartup
{
    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        // Build time: Markdown processors need IBevelMarkdown. Same helper as Program.cs.
        services.AddSiteMarkdown();
        // CSV (exhibitions). YAML (artist, series), JSONL (press), and Markdown (works) are built into Bevel.
        services.AddBevelFormats();
    }
}
