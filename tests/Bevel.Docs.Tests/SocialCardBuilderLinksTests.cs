using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Bevel.SocialCards;

namespace Bevel.Docs.Tests;

/// <summary>The "Open in builder" links in the docs use the builder's "#v=1&amp;s=base64url(JSON)" format (see social-card-builder-core.js).</summary>
public sealed class SocialCardBuilderLinksTests
{
    private static string Root()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "Bevel"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repo root not found");
    }

    private static string Decode(string s)
    {
        var b = s.Replace('-', '+').Replace('_', '/');
        b = b.PadRight(b.Length + (4 - b.Length % 4) % 4, '=');
        return Encoding.UTF8.GetString(Convert.FromBase64String(b));
    }

    [Fact]
    public void Each_style_section_links_to_the_builder_with_that_style()
    {
        var md = File.ReadAllText(Path.Combine(Root(), "docs", "Bevel.Docs", "Data", "Docs", "extensions", "bevel-socialcards", "design.md"));
        var seen = new List<string>();
        foreach (Match section in Regex.Matches(md, @"^### (?<h>[^\n]+)\n(?<body>.*?)(?=^#{2,3} |\z)", RegexOptions.Multiline | RegexOptions.Singleline))
        {
            var link = Regex.Match(section.Groups["body"].Value, @"\]\(/extensions/bevel-socialcards/builder/#v=1&s=(?<s>[A-Za-z0-9_-]+)\)");
            if (!link.Success) continue;
            using var json = JsonDocument.Parse(Decode(link.Groups["s"].Value));
            var style = json.RootElement.GetProperty("style").GetString()!;
            Assert.Equal(section.Groups["h"].Value.Trim().ToLowerInvariant().Replace(' ', '-'), style);
            Assert.Single(json.RootElement.EnumerateObject());
            seen.Add(style);
        }

        Assert.Equal(SocialCardStyles.All.Select(static s => s.Name).Order(), seen.Order());
    }
}
