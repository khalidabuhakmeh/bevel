using Bevel.Docs.Data.Markdown;

namespace Bevel.Docs.Tests;

public sealed class TableScrollExtensionTests
{
    [Fact]
    public void Wraps_markdown_tables_in_frame_viewport_and_scroll_region()
    {
        const string md = """
                          | Option | Templates | Meaning |
                          | --- | --- | --- |
                          | `--site-title "My Site"` | `bevel`, `bevel-blog` | Site title. Avoid double quotes and backslashes. |
                          """;

        var (html, _, d) = ExtensionHost.Render(md, new TableScrollExtension());

        Assert.Empty(d.Items);
        Assert.Contains("<div class=\"table-frame\"><div class=\"table-frame__viewport\"><div class=\"table-scroll\" role=\"region\" tabindex=\"0\" aria-label=\"Table\">", html);
        Assert.Contains("</table>\n</div></div></div>", html);
    }

    [Fact]
    public void Marks_prose_columns_and_leaves_code_columns_unmarked()
    {
        const string md = """
                          | Option | Default | Meaning |
                          | --- | --- | --- |
                          | `--no-sample-content` | `false` | Creates only one `welcome.md` post instead of sample posts. |
                          | `[GroupByFlag(name, trueText = "Yes", falseText = "No")]` | `null` | Short |
                          """;

        var (html, _, d) = ExtensionHost.Render(md, new TableScrollExtension());

        Assert.Empty(d.Items);
        Assert.Contains("<th>Option</th>", html);
        Assert.Contains("<th>Default</th>", html);
        Assert.Contains("<th class=\"col-prose\">Meaning</th>", html);
    }

    [Fact]
    public void Marks_long_multi_word_headers_as_wrappable_and_keeps_short_headers_single_line()
    {
        const string md = """
                          | Path base | Recommended `TrailingSlash` (`DirectoryIndex`) |
                          | --- | --- |
                          | `/repo` | `Always` |
                          """;

        var (html, _, d) = ExtensionHost.Render(md, new TableScrollExtension());

        Assert.Empty(d.Items);
        Assert.Contains("<th>Path base</th>", html);
        Assert.Contains("<th class=\"col-wrap\">Recommended <code>TrailingSlash</code> (<code>DirectoryIndex</code>)</th>", html);
    }
}
