using Bevel.Markdown.Internal;

namespace Bevel.Markdown;

/// <summary>
///     Returns the first image URL, or null. Requires <c>AddBevelMarkdown()</c> in your <c>IBevelDataStartup.ConfigureServices</c>.
///     Usage: <c>[Process&lt;FirstImageProcessor&gt;(nameof(RawMarkdown))] string? FirstImage</c>
/// </summary>
public sealed class FirstImageProcessor : IProcessor<string, string?>
{
    private readonly IBevelMarkdown _markdown;

    /// <summary>Creates the processor; resolved by Bevel's build-time DI.</summary>
    public FirstImageProcessor(IServiceProvider services) => _markdown = BevelMarkdownGuard.RequireAtBuild(services);

    /// <inheritdoc />
    public string? Process(string source) => _markdown.FirstImage(source);
}
