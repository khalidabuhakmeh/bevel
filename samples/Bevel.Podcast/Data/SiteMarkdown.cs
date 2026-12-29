using Bevel.Markdown;

namespace Bevel.Podcast.Data;

public static class SiteMarkdown
{
    public static IServiceCollection AddSiteMarkdown(this IServiceCollection services) =>
        services.AddBevelMarkdown(o => o.WordsPerMinute = 200);
}
