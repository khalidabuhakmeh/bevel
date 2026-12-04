using Bevel.StructuredData;
using Bevel.StructuredData.Internal;
using Markdig;

namespace Bevel.StructuredData.Tests;

public sealed class ReportHardeningTests : IDisposable
{
    private readonly string _root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "bevel-sd-hard-" + Guid.NewGuid().ToString("N"))).FullName;
    private readonly string _outside = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "bevel-sd-out-" + Guid.NewGuid().ToString("N"))).FullName;
    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch { /* best effort */ }
        try { Directory.Delete(_outside, true); } catch { /* best effort */ }
    }

    private static StructuredDataReportSnapshot Snap(string route, string id) =>
        new(DateTimeOffset.UtcNow, "2026-01-01", [new StructuredDataReportPage(route, [
            new StructuredDataReportIssue("BEVEL121", "warning", id, "Art<img src=x onerror=alert(1)>", "p|`x", "m", "https://developers.google.com/search/docs/appearance/structured-data/article"),
            new StructuredDataReportIssue("BEVEL121", "warning", id, "Article", "image", "m", "javascript:alert(1)")])]);

    [Fact]
    public void Markdown_neutralizes_html_links_and_table_breaking()
    {
        const string evil = "/a<img src=x onerror=alert(1)><script>alert(1)</script>](javascript:alert(1))|`tick`\r\nnext\n# h";
        var md = ReportFiles.Markdown(Snap(evil, "https://e.com/<script>x#" + evil));
        Assert.DoesNotContain('<', md);
        Assert.DoesNotContain("](javascript:", md);
        Assert.DoesNotContain("[docs](javascript", md);
        var rows = md.Split('\n').Where(l => l.StartsWith("| BEVEL121")).ToList();
        Assert.Equal(2, rows.Count);
        foreach (var r in rows)
        {
            var unescapedPipes = System.Text.RegularExpressions.Regex.Matches(r, @"(?<!\\)\|").Count;
            Assert.Equal(7, unescapedPipes); // 6 columns
        }

        Assert.Contains("[docs](https://developers.google.com/", rows[0]);
        var html = Markdown.ToHtml(md, new MarkdownPipelineBuilder().UsePipeTables().Build());
        Assert.DoesNotContain("<img", html);
        Assert.DoesNotContain("<script", html);
        Assert.DoesNotContain("href=\"javascript", html);
    }

    private static bool TryLink(string link, string target)
    {
        try { Directory.CreateSymbolicLink(link, target); return true; } catch { return false; }
    }

    [Fact]
    public void Normal_case_writes()
    {
        var dir = Path.Combine(_root, "obj", "bevel");
        Assert.Null(ReportFiles.TryWrite(Snap("/a", "x"), dir, _root));
        Assert.True(File.Exists(Path.Combine(dir, ReportFiles.MarkdownName)));
    }

    [Fact]
    public void Symlinked_component_to_outside_is_not_written()
    {
        if (!TryLink(Path.Combine(_root, "obj"), _outside)) return;
        var reason = ReportFiles.TryWrite(Snap("/a", "x"), Path.Combine(_root, "obj", "bevel"), _root);
        Assert.NotNull(reason);
        Assert.Empty(Directory.GetFileSystemEntries(_outside));
    }

    [Fact]
    public void Symlink_into_output_directory_is_not_written()
    {
        var output = Directory.CreateDirectory(Path.Combine(_root, "out")).FullName;
        if (!TryLink(Path.Combine(_root, "obj"), output)) return;
        var reason = ReportFiles.TryWrite(Snap("/a", "x"), Path.Combine(_root, "obj"), _root, output);
        Assert.NotNull(reason);
        Assert.Empty(Directory.GetFileSystemEntries(output));
    }

    [Fact]
    public void Output_directory_check_applies_without_links()
    {
        var output = Directory.CreateDirectory(Path.Combine(_root, "out")).FullName;
        Assert.NotNull(ReportFiles.TryWrite(Snap("/a", "x"), Path.Combine(output, "r"), _root, output));
        Assert.Empty(Directory.GetFileSystemEntries(output));
    }

    [Fact]
    public void Destination_file_symlink_is_not_followed()
    {
        var dir = Directory.CreateDirectory(Path.Combine(_root, "obj")).FullName;
        var victim = Path.Combine(_outside, "victim.md");
        File.WriteAllText(victim, "original");
        try { File.CreateSymbolicLink(Path.Combine(dir, ReportFiles.MarkdownName), victim); } catch { return; }
        Assert.NotNull(ReportFiles.TryWrite(Snap("/a", "x"), dir, _root));
        Assert.Equal("original", File.ReadAllText(victim));
        Assert.NotNull(new FileInfo(Path.Combine(dir, ReportFiles.MarkdownName)).LinkTarget);
    }

    [Theory]
    [InlineData("mailto:user:secret@example.com?token=abc")]
    [InlineData("javascript:alert(document.cookie)")]
    [InlineData("data:text/html;base64,SECRET")]
    [InlineData("ftp://user:pass@host/x?k=v")]
    [InlineData("//user:pass@host/x?token=t")]
    [InlineData("relative/path?token=abc")]
    [InlineData("user:pass@host/x")]
    public void Safe_redacts_uri_like_values(string input)
    {
        var s = DiagnosticText.Safe(input);
        foreach (var f in new[] { "secret", "pass", "abc", "SECRET", "token=t", "=v", "cookie" })
            Assert.DoesNotContain(f, s);
    }
}
