using Bevel.Formats;

namespace Bevel.Marketing.Data;

public sealed class DataStartup : IBevelDataStartup
{
    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        // Build time: Markdown processors need IBevelMarkdown. Same helper as Program.cs.
        services.AddSiteMarkdown();
        // TOML (product config) and CSV (benchmarks). YAML (plans), JSONL (FAQ), and Markdown (changelog) are built in.
        services.AddBevelFormats();
    }
}
