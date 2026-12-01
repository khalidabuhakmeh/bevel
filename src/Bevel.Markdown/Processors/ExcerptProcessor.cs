using Bevel.Markdown.Internal;

namespace Bevel.Markdown;

/// <summary>
///     Builds a plain-text excerpt (marker or ExcerptMaxLength from options; use a custom processor for per-member lengths). Requires <c>AddBevelMarkdown()</c> in your <c>IBevelDataStartup.ConfigureServices</c>.
///     Usage: <c>[Process&lt;ExcerptProcessor&gt;(nameof(RawMarkdown))] string Excerpt</c>
/// </summary>
public sealed class ExcerptProcessor : IProcessor<string, string>
{
    private readonly IBevelMarkdown _markdown;

    /// <summary>Creates the processor; resolved by Bevel's build-time DI.</summary>
    public ExcerptProcessor(IServiceProvider services) => _markdown = BevelMarkdownGuard.RequireAtBuild(services);

    /// <inheritdoc />
    public string Process(string source) => _markdown.Excerpt(source);
}
