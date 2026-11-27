using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Strop.SampleBlog.Data;

public sealed class BlogOptions
{
    public int WordsPerMinute { get; set; } = 220;
}

public interface IReadingTimeCalculator
{
    int Minutes(int wordCount);
}

internal sealed class ReadingTimeCalculator(IOptions<BlogOptions> options) : IReadingTimeCalculator
{
    public int Minutes(int wordCount)
        => Math.Max(1, (int)Math.Ceiling(wordCount / (double)Math.Max(1, options.Value.WordsPerMinute)));
}

public static class BlogServices
{
    /// <summary>Single source of truth: called by Program.cs and by the build-time DataStartup.</summary>
    public static IServiceCollection AddBlogServices(this IServiceCollection services, IConfiguration config)
    {
        services.Configure<BlogOptions>(config.GetSection("Blog"));
        services.AddSingleton<IReadingTimeCalculator, ReadingTimeCalculator>();
        return services;
    }
}
