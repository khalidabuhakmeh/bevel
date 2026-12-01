using Bevel.Markdown.Internal;

namespace Bevel.Markdown;

/// <summary>
///     Estimates reading minutes using the configured words per minute. Requires <c>AddBevelMarkdown()</c> in your <c>IBevelDataStartup.ConfigureServices</c>.
///     Usage: <c>[Process&lt;ReadingMinutesProcessor&gt;(nameof(RawMarkdown))] int ReadingMinutes</c>
/// </summary>
public sealed class ReadingMinutesProcessor : IProcessor<string, int>
{
    private readonly IBevelMarkdown _markdown;

    /// <summary>Creates the processor; resolved by Bevel's build-time DI.</summary>
    public ReadingMinutesProcessor(IServiceProvider services) => _markdown = BevelMarkdownGuard.RequireAtBuild(services);

    /// <inheritdoc />
    public int Process(string source) => _markdown.ReadingMinutes(source);
}
