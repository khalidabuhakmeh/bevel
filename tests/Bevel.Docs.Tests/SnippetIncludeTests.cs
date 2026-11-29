namespace Bevel.Docs.Tests;

public sealed class SnippetIncludeTests
{
    private const string Cs = """
                              using System;
                              // before
                              #region outer
                              class A
                              {
                                  #region inner
                                  int x;
                                  #endregion inner
                                  int y;
                              }
                              #endregion outer
                              """;

    private static string Read(string path) => path switch
    {
        "@/s/Program.cs" => Cs,
        "@/s/Page.razor" => "<p/>\n@* #region part *@\n  <b>hi</b>\n@* #endregion part *@\n",
        "@/s/c.yaml" => "a: 1\n# #region r\nb:\n  c: 2\n# #endregion r\n",
        "@/s/p.csproj" => "<P>\n<!-- #region pkg -->\n<Ref/>\n<!-- #endregion pkg -->\n</P>\n",
        _ => throw new FileNotFoundException(path)
    };

    private static (string Html, CollectingDiagnostics Diag) R(string md) => CodeBlockTests.Render(md, Read);

    [Fact]
    public void Region_is_included_dedented_with_nested_markers_stripped()
    {
        var (html, d) = R("<<< @/s/Program.cs#outer {2} showLineNumbers\n");
        Assert.Empty(d.Items);
        Assert.Contains("data-lang=\"csharp\"", html);
        Assert.Contains("<span class=\"code-block__title\">s/Program.cs</span>", html);
        Assert.Contains("data-highlight=\"2\"", html);
        Assert.Contains(">class A\n{\n    int x;\n    int y;\n}</code>", html);
        Assert.DoesNotContain("region", html);
    }

    [Fact]
    public void Inner_region_alone_and_title_override()
    {
        var (html, d) = R("<<< @/s/Program.cs#inner title=\"X.cs\"\n");
        Assert.Empty(d.Items);
        Assert.Contains(">int x;</code>", html);
        Assert.Contains(">X.cs<", html);
    }

    [Fact]
    public void No_region_includes_whole_file()
        => Assert.Contains("using System;", R("<<< @/s/Program.cs\n").Html);

    [Fact]
    public void Whole_file_include_strips_region_markers()
    {
        var html = R("<<< @/s/Program.cs\n").Html;
        Assert.DoesNotContain("region", html);
        Assert.Contains("class A", html);
    }

    [Fact]
    public void Razor_yaml_and_xml_markers()
    {
        Assert.Contains("data-lang=\"razor\"", R("<<< @/s/Page.razor#part\n").Html);
        Assert.Contains(">&lt;b&gt;hi&lt;/b&gt;</code>", R("<<< @/s/Page.razor#part\n").Html);
        var y = R("<<< @/s/c.yaml#r\n").Html;
        Assert.Contains("data-lang=\"yaml\"", y);
        Assert.Contains(">b:\n  c: 2</code>", y);
        var x = R("<<< @/s/p.csproj#pkg\n").Html;
        Assert.Contains("data-lang=\"xml\"", x);
        Assert.Contains(">&lt;Ref/&gt;</code>", x);
    }

    [Fact]
    public void Formatter_padding_around_nested_markers_is_removed()
    {
        // Rider puts a blank line on each side of every #region/#endregion. Stripping the inner markers must not
        // leave those blank lines behind as gaps in the snippet.
        var lines = """
                    #region record
                    public sealed record Session(
                        string Title,

                        #region group

                        DateTime Start,

                        #endregion group

                        int Minutes);
                    #endregion record
                    """.Split('\n').ToList();

        var body = Bevel.Docs.Data.Markdown.Extensions.SnippetIncludeExtension.ExtractRegion(lines, "record", out var error);

        Assert.Null(error);
        Assert.Equal(
            ["public sealed record Session(", "    string Title,", "    DateTime Start,", "    int Minutes);"],
            body);
    }

    [Fact]
    public void A_blank_line_on_only_one_side_of_a_marker_is_kept()
    {
        var lines = """
                    #region r
                    var a = 1;

                    #region inner
                    var b = 2;
                    #endregion inner
                    #endregion r
                    """.Split('\n').ToList();

        var body = Bevel.Docs.Data.Markdown.Extensions.SnippetIncludeExtension.ExtractRegion(lines, "r", out _);

        Assert.Equal(["var a = 1;", "", "var b = 2;"], body);
    }

    [Fact]
    public void Missing_file_missing_region_and_traversal_are_errors()
    {
        Assert.Contains(R("<<< @/s/nope.cs\n").Diag.Items, i => i is { IsError: true, Code: "DOCS026" });
        var (_, d) = R("text\n\n<<< @/s/Program.cs#nope\n");
        Assert.Contains(d.Items, i => i is { IsError: true, Code: "DOCS027" });
        Assert.Contains(R("<<< @/../secret.txt\n").Diag.Items, i => i is { IsError: true, Code: "DOCS025" });
        Assert.Contains(R("<<< @/a/../../x.cs\n").Diag.Items, i => i is { IsError: true, Code: "DOCS025" });
    }

    [Fact]
    public void Bad_range_in_meta_is_an_error()
        => Assert.Contains(R("<<< @/s/Program.cs#inner {7}\n").Diag.Items, i => i.Code == "DOCS025");
}
