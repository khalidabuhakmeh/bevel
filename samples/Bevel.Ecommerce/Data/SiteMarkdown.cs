using Bevel.Markdown;

namespace Bevel.Ecommerce.Data;

public static class SiteMarkdown
{
    /// <summary>
    ///     The one place Markdown is configured. Call it from BOTH <c>DataStartup</c> (build time: processors) and
    ///     <c>Program.cs</c> (render time: <c>&lt;MarkdownContent&gt;</c>), so both use one pipeline.
    /// </summary>
    public static IServiceCollection AddSiteMarkdown(this IServiceCollection services)
    {
        return services.AddBevelMarkdown(o => o.WordsPerMinute = 220);
    }
}
