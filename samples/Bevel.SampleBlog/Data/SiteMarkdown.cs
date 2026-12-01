using Bevel.Markdown;

namespace Bevel.SampleBlog.Data;

public static class SiteMarkdown
{
    /// <summary>
    ///     The one place Markdown is configured. Call it from BOTH <c>DataStartup</c> (build time: the processors run
    ///     then) and <c>Program.cs</c> (render time: <c>&lt;MarkdownContent&gt;</c> and <c>IBevelMarkdown</c>), so both
    ///     use the same pipeline. Bevel keeps the two service containers separate; sharing this method is a convention.
    /// </summary>
    #region site-markdown
    public static IServiceCollection AddSiteMarkdown(this IServiceCollection services)
    {
        return services.AddBevelMarkdown(o =>
        {
            o.WordsPerMinute = 220;
            // Defaults: advanced extensions + GitHub heading ids. Add more Markdig extensions here:
            // o.Pipeline(b => b.UseSomething());
        });
    }
    #endregion site-markdown
}
