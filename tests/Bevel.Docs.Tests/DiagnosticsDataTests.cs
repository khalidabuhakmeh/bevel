using System.Text.RegularExpressions;

namespace Bevel.Docs.Tests;

public sealed class DiagnosticsDataTests
{
    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "Bevel"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repo root not found");
    }

    private static List<string> YamlCodes()
        => Regex.Matches(
                File.ReadAllText(Path.Combine(RepoRoot(), "docs", "Bevel.Docs", "Data", "Diagnostics",
                    "diagnostics.yml")), @"^- code: (BEVEL(?:MD)?\d{3})\s*$", RegexOptions.Multiline)
            .Select(static m => m.Groups[1].Value).ToList();

    [Fact]
    public void Every_BEVEL_code_in_src_has_an_entry()
    {
        var used = Directory.EnumerateFiles(Path.Combine(RepoRoot(), "src"), "*.*", SearchOption.AllDirectories)
            .Where(static f =>
                f.EndsWith(".cs") && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") &&
                !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .SelectMany(static f => Regex.Matches(File.ReadAllText(f), @"BEVEL\d{3}").Select(static m => m.Value))
            .Distinct().Order().ToList();
        var documented = YamlCodes();
        Assert.Empty(used.Except(documented));
        Assert.Contains("BEVEL096", documented);
        Assert.Contains("BEVEL097", documented);
    }

    [Fact]
    public void Codes_are_unique_and_complete()
    {
        var codes = YamlCodes();
        Assert.Equal(codes.Count, codes.Distinct().Count());
        var text = File.ReadAllText(Path.Combine(RepoRoot(), "docs", "Bevel.Docs", "Data", "Diagnostics",
            "diagnostics.yml"));
        Assert.Equal(codes.Count,
            Regex.Matches(text, @"^  (severity|title|summary|meaning|example|fix|related|since):",
                RegexOptions.Multiline).Count / 8);
    }

    private static string FieldOf(string block, string field)
    {
        var m = Regex.Match(block, $@"^  {field}:(?: \|-?\n(?<b>(?:    .*\n?|\n)+)| ""(?<q>.*)"")",
            RegexOptions.Multiline);
        return (m.Groups["b"].Success ? m.Groups["b"].Value : m.Groups["q"].Value).Trim();
    }

    private static List<(string Code, string Block)> Blocks()
    {
        var text = File.ReadAllText(Path.Combine(RepoRoot(), "docs", "Bevel.Docs", "Data", "Diagnostics",
            "diagnostics.yml"));
        return Regex.Split(text, @"(?m)^(?=- code: )").Where(static b => b.StartsWith("- code: "))
            .Select(static b => (Regex.Match(b, @"BEVEL(?:MD)?\d{3}").Value, b)).ToList();
    }

    [Fact]
    public void Every_code_has_summary_meaning_example_and_fix()
    {
        foreach (var (code, block) in Blocks())
        {
            Assert.False(string.IsNullOrWhiteSpace(FieldOf(block, "summary")), $"{code} summary");
            Assert.False(string.IsNullOrWhiteSpace(FieldOf(block, "meaning")), $"{code} meaning");
            Assert.False(string.IsNullOrWhiteSpace(FieldOf(block, "fix")), $"{code} fix");
            Assert.False(string.IsNullOrWhiteSpace(FieldOf(block, "title")), $"{code} title");
            var example = FieldOf(block, "example");
            Assert.Contains(code, example);
            Assert.DoesNotMatch(@"(^|\s)\.\.\.(\s|$)|…", example); // no truncated messages
            Assert.True(FieldOf(block, "summary").Length <= 120, $"{code} summary is longer than 120 characters");
        }
    }

    [Fact]
    public void Related_uids_resolve_to_pages_or_codes()
    {
        var docs = Path.Combine(RepoRoot(), "docs", "Bevel.Docs", "Data", "Docs");
        var pages = Directory.EnumerateFiles(docs, "*.md", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(docs, f).Replace('\\', '/')[..^3])
            .Where(static p => !p.EndsWith("_index", StringComparison.Ordinal))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var codes = YamlCodes().ToHashSet();
        foreach (var (code, block) in Blocks())
        {
            var related = Regex
                .Matches(block[block.IndexOf("\n  related:", StringComparison.Ordinal)..], @"^    - (\S+)\s*$",
                    RegexOptions.Multiline).Select(static m => m.Groups[1].Value).ToList();
            Assert.NotEmpty(related);
            foreach (var uid in related)
            {
                Assert.True(pages.Contains(uid) || codes.Contains(uid), $"{code}: related '{uid}' does not resolve");
                Assert.NotEqual(code, uid);
            }
        }
    }
}
