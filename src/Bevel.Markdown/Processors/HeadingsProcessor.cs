using Bevel.Markdown.Internal;

namespace Bevel.Markdown;

/// <summary>
///     Extracts the headings (level, text, id). Requires <c>AddBevelMarkdown()</c> in your <c>IBevelDataStartup.ConfigureServices</c>.
///     Usage: <c>[Process&lt;HeadingsProcessor&gt;(nameof(RawMarkdown))] IReadOnlyList&lt;MarkdownHeading&gt; Headings</c>
/// </summary>
public sealed class HeadingsProcessor : IProcessor<string, IReadOnlyList<MarkdownHeading>>
{
    private readonly IBevelMarkdown _markdown;

    /// <summary>Creates the processor; resolved by Bevel's build-time DI.</summary>
    public HeadingsProcessor(IServiceProvider services) => _markdown = BevelMarkdownGuard.RequireAtBuild(services);

    /// <inheritdoc />
    public IReadOnlyList<MarkdownHeading> Process(string source) => _markdown.Headings(source);
}
