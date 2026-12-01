using Microsoft.Extensions.DependencyInjection;

namespace Bevel.Markdown.Internal;

internal static class BevelMarkdownGuard
{
    private const string BuildMessage =
        "Bevel.Markdown processors need services.AddBevelMarkdown() in your IBevelDataStartup.ConfigureServices. " +
        "Put it in one shared extension method under Data/ and call that method from both your DataStartup and Program.cs, " +
        "so build and render use the same pipeline.";

    public static IBevelMarkdown Require(IServiceProvider sp, string diagnosticId, string message)
    {
        ArgumentNullException.ThrowIfNull(sp);
        if (sp.GetService<BevelMarkdownMarker>() is null || sp.GetService<IBevelMarkdown>() is not { } md)
            throw new BevelMarkdownException(diagnosticId, Diagnostics.Format(diagnosticId, message));
        return md;
    }

    /// <summary>Build-time (processor) guard: BEVELMD001.</summary>
    public static IBevelMarkdown RequireAtBuild(IServiceProvider sp) => Require(sp, Diagnostics.MissingAtBuild, BuildMessage);
}
