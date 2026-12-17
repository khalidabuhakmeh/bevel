using Bevel.Docs.Data.Markdown;

namespace Bevel.Docs.Tests;

public sealed class AlertExtensionTests
{
    [Theory]
    [InlineData("NOTE", "note", "Note", "info")]
    [InlineData("TIP", "tip", "Tip", "lightbulb")]
    [InlineData("IMPORTANT", "important", "Important", "priority_high")]
    [InlineData("WARNING", "warning", "Warning", "warning")]
    [InlineData("CAUTION", "caution", "Caution", "dangerous")]
    [InlineData("TRY", "try", "Try it", "play_arrow")]
    public void Renders_every_kind(string kind, string css, string label, string icon)
    {
        var (html, _, d) = ExtensionHost.Render($"> [!{kind}]\n> Body with `code`.\n", new AlertExtension());
        Assert.Empty(d.Items);
        Assert.Contains($"<aside class=\"alert alert--{css}\" role=\"note\">", html);
        Assert.Contains($"<span class=\"icon\" aria-hidden=\"true\">{icon}</span>", html);
        Assert.Contains($"<p class=\"alert__label\">{label}</p>", html);
        Assert.Contains("<p>Body with <code>code</code>.</p>", html);
        Assert.Contains("</aside>", html);
    }

    [Fact]
    public void Plain_quote_is_untouched()
    {
        var (html, _, d) = ExtensionHost.Render("> just a quote\n", new AlertExtension());
        Assert.Empty(d.Items);
        Assert.Contains("<blockquote>", html);
    }

    [Fact]
    public void Unknown_kind_is_an_error_with_file_line()
    {
        var (_, _, d) = ExtensionHost.Render("Intro\n\n> [!DANGER]\n> Nope.\n", new AlertExtension());
        var error = Assert.Single(d.Items);
        Assert.True(error.IsError);
        Assert.Equal("DOCS010", error.Code);
        Assert.Equal(3, error.Line);
    }

    [Fact]
    public void Try_callout_works_inside_a_list_item_and_in_lowercase()
    {
        var (html, _, d) = ExtensionHost.Render("- item\n\n  > [!try]\n  > Run `dotnet watch`.\n", new AlertExtension());
        Assert.Empty(d.Items);
        Assert.Contains("<aside class=\"alert alert--try\" role=\"note\">", html);
        Assert.Contains("<p class=\"alert__label\">Try it</p>", html);
    }

    [Fact]
    public void Every_blockquote_continuation_line_starts_with_angle_bracket()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Bevel.slnx"))) dir = dir.Parent;
        var docsRoot = Path.Combine(dir!.FullName, "docs", "Bevel.Docs", "Data", "Docs");

        var offenders = new List<string>();
        foreach (var file in Directory.EnumerateFiles(docsRoot, "*.md", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(docsRoot, file).Replace('\\', '/');
            var inFence = false;
            var inQuote = false;
            var lines = File.ReadAllLines(file);
            for (var i = 0; i < lines.Length; i++)
            {
                var trimmed = lines[i].Trim();
                if (trimmed.StartsWith("```", StringComparison.Ordinal) || trimmed.StartsWith("~~~", StringComparison.Ordinal))
                {
                    inFence = !inFence;
                    inQuote = false;
                    continue;
                }

                if (inFence) continue;

                if (trimmed.StartsWith('>'))
                    inQuote = true;
                else if (trimmed.Length == 0 || trimmed.StartsWith("<!--", StringComparison.Ordinal))
                    inQuote = false;
                else if (inQuote)
                    offenders.Add($"{rel}:{i + 1}: {trimmed}");
            }
        }

        Assert.True(offenders.Count == 0, "Blockquote continuation lines must start with '>':\n" + string.Join("\n", offenders));
    }
}
