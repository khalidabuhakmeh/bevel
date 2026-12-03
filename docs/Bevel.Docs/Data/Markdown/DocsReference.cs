namespace Bevel.Docs.Data.Markdown;

/// <summary>The reference datasets (diagnostics and options) as seen at build time, for xrefs and generated pages.</summary>
public sealed record DocsReference(IReadOnlyList<DiagnosticEntry> Diagnostics, IReadOnlyList<OptionSet> Options)
{
    public static DocsReference Empty { get; } = new([], []);

    /// <summary>Marker for pages synthesized from <see cref="Diagnostics" /> (they have no .md file).</summary>
    public const string DiagnosticsDirectory = "reference/diagnostics/";

    /// <summary>One generated page per diagnostic code: <c>/reference/diagnostics/bevel012/</c>.</summary>
    public IEnumerable<DocPage> DiagnosticPages() => Diagnostics.Select(static d =>
    {
        var order = int.TryParse(d.Code.AsSpan(5), out var n) ? n : 0;
        var related = string.Join('\n', d.Related.Select(static r => $"- <xref:{r}>"));
        var markdown = string.Join("\n\n",
            "## What it means", d.Meaning.Trim(),
            "## Example message", $"```text\n{d.Example.Trim()}\n```",
            "## How to fix", d.Fix.Trim(),
            "## Related", related).ReplaceLineEndings("\n");
        return new DocPage(d.Code, d.Summary, d.Slug, $"{DiagnosticsDirectory}{d.Slug}.md", markdown, order, d.Since);
    });
}
