using Bevel.Markdown;

namespace Bevel.Announcement.Data;

public static class SiteMarkdown
{
    /// <summary>
    ///     Shared Markdown setup called by both <see cref="DataStartup" /> (build time) and <c>Program.cs</c> (render time)
    ///     so processors and <c>&lt;MarkdownContent&gt;</c> use the same pipeline.
    /// </summary>
    public static IServiceCollection AddSiteMarkdown(this IServiceCollection services) =>
        services.AddBevelMarkdown(options => options.WordsPerMinute = 190);
}
