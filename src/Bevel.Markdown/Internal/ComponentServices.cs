using Microsoft.Extensions.DependencyInjection;

namespace Bevel.Markdown.Internal;

internal static class ComponentServices
{
    public static IBevelMarkdown Require(IServiceProvider services) =>
        services.GetService<IBevelMarkdown>() ?? throw new BevelMarkdownException(
            Diagnostics.MissingAtRender,
            Diagnostics.Format(
                Diagnostics.MissingAtRender,
                "Bevel.Markdown components need IBevelMarkdown. Put builder.Services.AddBevelMarkdown(...) in one shared extension method under Data/ (for example AddSiteMarkdown()) and call it from both your IBevelDataStartup and Program.cs, or pass a pre-rendered Rendered value."));
}
