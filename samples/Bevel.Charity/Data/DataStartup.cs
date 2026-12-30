using Bevel.Formats;

namespace Bevel.Charity.Data;

public sealed class DataStartup : IBevelDataStartup
{
    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        // Build time: Markdown processors need IBevelMarkdown. Same helper as Program.cs.
        services.AddSiteMarkdown();
        // TOML (board) and CSV (Form 990 history, work parties). YAML (org), JSONL (dispatches), and Markdown (programs) are built in.
        services.AddBevelFormats();
    }
}
