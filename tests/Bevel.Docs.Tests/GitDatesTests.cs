using Bevel.Docs.Data;
using Bevel.Docs.Data.Markdown;
using Xunit;

namespace Bevel.Docs.Tests;

public sealed class GitDatesTests
{
    [Fact]
    public void Build_maps_dates_onto_pages()
    {
        var first = DateTimeOffset.Parse("2026-01-01T00:00:00Z");
        var last = DateTimeOffset.Parse("2026-02-01T00:00:00Z");
        var seen = new List<string>();
        var pages = DocsBuild.Build(Pages.Sample(), null, new CollectingDiagnostics(), dateOf: p =>
        {
            seen.Add(p);
            return p.EndsWith("a/alpha.md", StringComparison.Ordinal) ? (first, last) : null;
        });
        var alpha = pages.Single(p => p.SourcePath == "a/alpha.md");
        Assert.Equal(first, alpha.Published);
        Assert.Equal(last, alpha.Modified);
        Assert.Null(pages.Single(p => p.SourcePath == "a/zeta.md").Published);
        Assert.Contains("docs/Bevel.Docs/Data/Docs/a/alpha.md", seen);
    }

    [Fact]
    public void Build_without_a_date_source_leaves_dates_empty()
    {
        Assert.All(Pages.Build(Pages.Sample()), p => { Assert.Null(p.Published); Assert.Null(p.Modified); });
    }

    [Fact]
    public void Diagnostic_pages_take_their_dates_from_diagnostics_yml()
    {
        var first = DateTimeOffset.Parse("2026-03-01T00:00:00Z");
        var last = DateTimeOffset.Parse("2026-04-01T00:00:00Z");
        var reference = new DocsReference(
            [new DiagnosticEntry("BEVEL138", "Warning", "Shallow", "s", "m", "BEVEL138: x", "f", [], "0.12")], []);
        var pages = DocsBuild.Build(Pages.Sample(), null, new CollectingDiagnostics(), reference: reference,
            dateOf: p => p == "docs/Bevel.Docs/Data/Diagnostics/diagnostics.yml" ? (first, last) : null);
        var page = pages.Single(p => p.Url.EndsWith("/diagnostics/bevel138/", StringComparison.Ordinal));
        Assert.Equal(first, page.Published);
        Assert.Equal(last, page.Modified);
    }
}
