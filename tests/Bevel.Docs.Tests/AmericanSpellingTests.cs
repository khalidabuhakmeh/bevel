using System.Text.RegularExpressions;

namespace Bevel.Docs.Tests;

/// <summary>
///     Guards the American English spelling rule in docs and prose. Skips fenced code blocks and lines
///     containing <c>&lt;!-- spelling: allow --&gt;</c>.
/// </summary>
public sealed class AmericanSpellingTests
{
    private static readonly Regex British = new(
        @"\b(" +
        @"colour\w*|behaviour\w*|honour\w*|neighbour\w*|favourit\w*|" +
        @"centred?|centring|centres?|catalogues?|cataloguing|labell(ed|ing)|modell(ed|ing)|cancell(ed|ing)|travell(ed|ing|er|ers)|" +
        @"signall(ed|ing)|analys(e|es|ed|ing)|licences?|licenced|whilst|amongst|programmes?|dialogues?|maths|greys?|greyed|" +
        @"customis\w+|organis(e|es|ed|ing|ation|ations|er|ers)|recognis\w+|initialis\w+|serialis\w+|normalis\w+|synthesis(e|es|ed|ing)|" +
        @"rasteris\w+|optimis\w+|summaris\w+|prioritis\w+|finalis\w+|minimis\w+|maximis\w+|visualis\w+|localis\w+|authoris\w+|" +
        @"utilis\w+|standardis\w+|specialis\w+|generalis\w+|realis(e|es|ed|ing|ation)|emphasis(e|es|ed|ing)|capitalis\w+|" +
        @"sanitis\w+|stabilis\w+|categoris\w+|characteris\w+|apologis\w+|criticis(e|es|ed|ing)|memoris\w+|" +
        @"parameteris\w+|centralis\w+|modernis\w+|harmonis\w+|synchronis\w+|virtualis\w+|materialis\w+|randomis\w+|penalis\w+|" +
        @"labelling|tokenis\w+|itemis\w+|ageing|grey" +
        @")\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "Bevel"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repo root not found");
    }

    private static IEnumerable<string> Files(string root)
    {
        var docs = Path.Combine(root, "docs", "Bevel.Docs");
        var list = new List<string>();
        var data = Path.Combine(docs, "Data");
        if (Directory.Exists(data))
            list.AddRange(Directory.EnumerateFiles(data, "*.*", SearchOption.AllDirectories)
                .Where(f => f.EndsWith(".md") || f.EndsWith(".yml")));
        list.AddRange(Directory.EnumerateFiles(docs, "*.md", SearchOption.TopDirectoryOnly));
        foreach (var f in new[] { "README.md", "CHANGELOG.md" }) list.Add(Path.Combine(root, f));
        list.AddRange(Directory.EnumerateFiles(Path.Combine(root, "src"), "README.md", SearchOption.AllDirectories));
        var tpl = Path.Combine(root, "src", "Bevel.Templates", "content");
        if (Directory.Exists(tpl))
            list.AddRange(Directory.EnumerateFiles(tpl, "*.md", SearchOption.AllDirectories));
        return list.Where(f => File.Exists(f) && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")
                                              && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                                              && !f.Contains($"{Path.DirectorySeparatorChar}.nuget{Path.DirectorySeparatorChar}")).Distinct();
    }

    [Fact]
    public void Prose_uses_american_spelling()
    {
        var root = RepoRoot();
        var hits = new List<string>();
        foreach (var file in Files(root))
        {
            var inFence = false;
            var n = 0;
            foreach (var line in File.ReadLines(file))
            {
                n++;
                var t = line.TrimStart();
                if (t.StartsWith("```") || t.StartsWith("~~~")) { inFence = !inFence; continue; }
                if (inFence || line.Contains("spelling: allow")) continue;
                foreach (Match m in British.Matches(line))
                    hits.Add($"{Path.GetRelativePath(root, file)}:{n}: '{m.Value}'");
            }
        }

        Assert.True(hits.Count == 0, "British spellings found (use American English, or add <!-- spelling: allow -->):\n" + string.Join("\n", hits));
    }

    [Theory]
    [InlineData("colour")]
    [InlineData("behaviour")]
    [InlineData("Customise")]
    [InlineData("catalogue")]
    [InlineData("labelled")]
    public void Pattern_catches_british(string word) => Assert.Matches(British, word);

    [Theory]
    [InlineData("rise")]
    [InlineData("precise")]
    [InlineData("otherwise")]
    [InlineData("exercise")]
    [InlineData("advertise")]
    [InlineData("noise")]
    [InlineData("surprise")]
    [InlineData("compromise")]
    [InlineData("promise")]
    [InlineData("analysis")]
    [InlineData("criticism")]
    [InlineData("color")]
    [InlineData("gray")]
    public void Pattern_ignores_safe_words(string word) => Assert.DoesNotMatch(British, word);
}
