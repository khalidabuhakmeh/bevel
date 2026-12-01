using Bevel.Markdown;

namespace Bevel.Conference.Data;

public static class SiteMarkdown
{
    /// <summary>
    ///     The one place Markdown is configured. Program.cs calls it (render time: <c>&lt;MarkdownContent&gt;</c>) and
    ///     <c>DataStartup</c> calls it (build time: processors). Bevel keeps those two containers separate, so sharing
    ///     this method is a convention that keeps both pipelines identical.
    /// </summary>
    public static IServiceCollection AddSiteMarkdown(this IServiceCollection services)
    {
        return services.AddBevelMarkdown();
    }
}
