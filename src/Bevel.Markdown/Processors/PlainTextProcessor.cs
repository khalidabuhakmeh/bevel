using Bevel.Markdown.Internal;

namespace Bevel.Markdown;

/// <summary>
///     Strips markdown to plain text. Requires <c>AddBevelMarkdown()</c> in your <c>IBevelDataStartup.ConfigureServices</c>.
///     Usage: <c>[Process&lt;PlainTextProcessor&gt;(nameof(RawMarkdown))] string PlainText</c>
/// </summary>
public sealed class PlainTextProcessor : IProcessor<string, string>
{
    private readonly IBevelMarkdown _markdown;

    /// <summary>Creates the processor; resolved by Bevel's build-time DI.</summary>
    public PlainTextProcessor(IServiceProvider services) => _markdown = BevelMarkdownGuard.RequireAtBuild(services);

    /// <inheritdoc />
    public string Process(string source) => _markdown.PlainText(source);
}
