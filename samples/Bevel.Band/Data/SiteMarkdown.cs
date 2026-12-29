using Bevel.Markdown;

namespace Bevel.Band.Data;

public static class SiteMarkdown
{
    public static IServiceCollection AddSiteMarkdown(this IServiceCollection services) =>
        services.AddBevelMarkdown(o => o.WordsPerMinute = 200);
}
