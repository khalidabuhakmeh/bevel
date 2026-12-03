#region data-startup
namespace Bevel.SampleBlog.Data;

public sealed class DataStartup : IBevelDataStartup
{
    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        // Build time: the Markdown processors on BlogPost need IBevelMarkdown. Same method as Program.cs, so both use one pipeline.
        services.AddSiteMarkdown();
    }
}
#endregion data-startup
