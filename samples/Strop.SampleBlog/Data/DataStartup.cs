namespace Strop.SampleBlog.Data;

public sealed class DataStartup : IStropDataStartup
{
    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddBlogServices(configuration);
    }
}
