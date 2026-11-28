namespace Bevel.SampleBlog.Data;

public sealed class DataStartup : IBevelDataStartup
{
    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddBlogServices(configuration);
    }
}
