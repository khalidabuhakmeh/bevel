namespace Bevel.Conference.Data;

public sealed class DataStartup : IBevelDataStartup
{
    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        // Same call as Program.cs. No processors use Markdown yet, but a build-time processor would need it.
        services.AddSiteMarkdown();
    }
}
