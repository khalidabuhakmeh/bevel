using Bevel.Markdown.Internal;

namespace Bevel.Markdown;

/// <summary>
///     Counts the words in markdown. Requires <c>AddBevelMarkdown()</c> in your <c>IBevelDataStartup.ConfigureServices</c>.
///     Usage: <c>[Process&lt;WordCountProcessor&gt;(nameof(RawMarkdown))] int WordCount</c>
/// </summary>
public sealed class WordCountProcessor : IProcessor<string, int>
{
    private readonly IBevelMarkdown _markdown;

    /// <summary>Creates the processor; resolved by Bevel's build-time DI.</summary>
    public WordCountProcessor(IServiceProvider services) => _markdown = BevelMarkdownGuard.RequireAtBuild(services);

    /// <inheritdoc />
    public int Process(string source) => _markdown.WordCount(source);
}
