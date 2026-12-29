using Bevel.Markdown;

namespace Bevel.Portfolio.Data;

public static class SiteMarkdown
{
    public static IServiceCollection AddSiteMarkdown(this IServiceCollection services) =>
        services.AddBevelMarkdown(o => o.WordsPerMinute = 180);
}
