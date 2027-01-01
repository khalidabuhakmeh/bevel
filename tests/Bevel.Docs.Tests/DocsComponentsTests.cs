using System.Reflection;
using System.Text.Json;
using Bevel.Docs.Components.Docs;
using Bevel.Docs.Data;
using Bevel.Docs.Data.Markdown;
using Bevel.Markdown;
using Microsoft.AspNetCore.Components;
using System.Text.RegularExpressions;

namespace Bevel.Docs.Tests;

public sealed class DocsComponentsTests
{
    private static readonly string[] Seven =
        ["Since", "DiagnosticTable", "OptionsTable", "Screenshot", "TemplatePicker", "SocialCardBuilder", "JsonLdVisualizer"];

    [Fact]
    public void Always_mode_segments_round_trip_through_the_doc_page_snapshot()
    {
        const string md = "# T\n\n<Since Version=\"0.2\" />\n\nText\n\n<OptionsTable For=\"MSBuild\" Only=\"A, B\" />\n";
        var d = new CollectingDiagnostics();
        var page = Pages.Make("a/p.md", "P", md: md);
        var r = DocsMarkdown.Render(md, new DocsRenderContext(page, [page], d));
        Assert.Empty(d.Items);
        Assert.NotNull(r.Segments);
        Assert.Equal(["Since", "OptionsTable"], r.Segments.Where(s => s.Component is not null).Select(s => s.Component));

        var stored = page with { BodyHtml = r.Html, Segments = r.Segments, LineOffset = 3 };
        var back = JsonSerializer.Deserialize<DocPage>(JsonSerializer.Serialize(stored))!;
        Assert.Equal(stored.Segments!.Count, back.Segments!.Count);
        for (var i = 0; i < stored.Segments.Count; i++)
        {
            Assert.Equal(stored.Segments[i].Html, back.Segments[i].Html);
            Assert.Equal(stored.Segments[i].Component, back.Segments[i].Component);
            Assert.Equal(stored.Segments[i].Line, back.Segments[i].Line);
            Assert.Equal(stored.Segments[i].Parameters?.Select(p => (p.Name, p.Value)),
                back.Segments[i].Parameters?.Select(p => (p.Name, p.Value)));
        }

        Assert.Equal(3, back.LineOffset);
    }

    [Fact]
    public void Tag_syntax_problems_fail_with_the_file_line()
    {
        var d = new CollectingDiagnostics();
        var page = Pages.Make("a/p.md", "P", md: "x");
        DocsMarkdown.Render("# T\n\n<Since Versoin=1 />\n", new DocsRenderContext(page, [page], d));
        Assert.Contains(d.Items, static i => i.IsError && i.Code.StartsWith("BEVELMD", StringComparison.Ordinal));
    }

    [Fact]
    public void Each_of_the_components_is_registered()
    {
        foreach (var name in Seven)
        {
            var type = typeof(Since).Assembly.GetType("Bevel.Docs.Components.Docs." + name);
            Assert.NotNull(type);
            Assert.Equal(name, type.GetCustomAttribute<MarkdownComponentAttribute>()?.Name ?? type.Name);
            Assert.True(typeof(IComponent).IsAssignableFrom(type));
        }
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "Bevel"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repo root not found");
    }

    [Fact]
    public void Every_For_value_used_in_the_docs_is_an_OptionsSource()
    {
        var used = Directory.GetFiles(Path.Combine(RepoRoot(), "docs/Bevel.Docs/Data/Docs"), "*.md", SearchOption.AllDirectories)
            .SelectMany(static f => Regex.Matches(File.ReadAllText(f), @"^<OptionsTable For=""(\w+)""", RegexOptions.Multiline))
            .Select(static m => m.Groups[1].Value).Distinct().ToList();
        Assert.NotEmpty(used);
        foreach (var name in used)
            Assert.True(Enum.TryParse<OptionsSource>(name, out _), name);
    }

    [Fact]
    public void OptionsSource_covers_every_options_file()
    {
        var root = RepoRoot();
        var ids = Directory.GetFiles(Path.Combine(root, "docs/Bevel.Docs/Data/Options"), "*.yml")
            .Select(static f => File.ReadLines(f).First(static l => l.StartsWith("id:", StringComparison.Ordinal))[3..].Trim())
            .Order().ToList();
        Assert.Equal(ids, Enum.GetNames<OptionsSource>().Order().ToList());
    }
}
