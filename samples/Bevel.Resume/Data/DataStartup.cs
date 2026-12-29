using Bevel.Formats;

namespace Bevel.Resume.Data;

public sealed class DataStartup : IBevelDataStartup
{
    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddSiteMarkdown();
        // CSV (skills matrix) and TOML (endorsements). JSONL (talks) and YAML (profile) are built into Bevel.
        services.AddBevelFormats();
    }
}
