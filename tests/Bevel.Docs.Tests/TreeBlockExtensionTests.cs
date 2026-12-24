using Bevel.Docs.Data.Markdown;

namespace Bevel.Docs.Tests;

public sealed class TreeBlockExtensionTests
{
    [Fact]
    public void Glyph_input_renders_depths_icons_notes_and_highlight()
    {
        var md = "```tree\nData/\n├── Posts/\n│   └── hello.md *  # your first post\n└── Authors.yml\n```\n";
        var (html, _, d) = ExtensionHost.Render(md, new TreeBlockExtension());
        Assert.Empty(d.Items);
        Assert.Contains("<ul class=\"file-tree\" aria-label=\"File tree\" tabindex=\"0\">", html);
        Assert.Contains(
            "file-tree__row--folder\" style=\"--depth:0\"><span class=\"file-tree__icon\"><span class=\"icon\" aria-hidden=\"true\">folder_open</span></span><span class=\"file-tree__name\">Data/</span>",
            html);
        Assert.Contains("file-tree__row--file file-tree__row--highlight\" style=\"--depth:2\"", html);
        Assert.Contains(
            "<span class=\"file-tree__name\">hello.md</span><span class=\"file-tree__note\">your first post</span>",
            html);
        Assert.Contains("data_object</span></span><span class=\"file-tree__name\">Authors.yml</span>", html);
        Assert.Contains("style=\"--depth:1\"", html);
    }

    [Fact]
    public void Indentation_input_works()
    {
        var (html, _, _) = ExtensionHost.Render("```tree\nsrc/\n  Program.cs\n  Pages/\n    Home.razor\n```\n",
            new TreeBlockExtension());
        Assert.Contains("code</span></span><span class=\"file-tree__name\">Program.cs</span>", html);
        Assert.Contains(
            "--depth:2\"><span class=\"file-tree__icon\"><span class=\"icon\" aria-hidden=\"true\">code</span></span><span class=\"file-tree__name\">Home.razor",
            html);
    }

    [Fact]
    public void Names_are_escaped_and_other_fences_untouched()
    {
        var (html, _, _) = ExtensionHost.Render("```tree\n<x>.md\n```\n\n```csharp\nvar a = 1;\n```\n",
            new TreeBlockExtension());
        Assert.Contains("&lt;x&gt;.md", html);
        Assert.Contains("language-csharp", html);
    }

    [Fact]
    public void Empty_tree_is_an_error()
    {
        var (_, _, d) = ExtensionHost.Render("```tree\n```\n", new TreeBlockExtension());
        Assert.Equal("DOCS015", Assert.Single(d.Items).Code);
    }
}
