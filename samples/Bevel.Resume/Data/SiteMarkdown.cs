using Bevel.Markdown;

namespace Bevel.Resume.Data;

public static class SiteMarkdown
{
    /// <summary>
    ///     Shared Markdown setup called by both <see cref="DataStartup" /> (build time) and <c>Program.cs</c> (render time).
    /// </summary>
    public static IServiceCollection AddSiteMarkdown(this IServiceCollection services) =>
        services.AddBevelMarkdown(options => options.WordsPerMinute = 210);
}
