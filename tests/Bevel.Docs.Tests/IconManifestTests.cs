using System.Text.RegularExpressions;
using Bevel.Docs.Data.Markdown;

namespace Bevel.Docs.Tests;

/// <summary>Every icon ligature used in Razor, C#, JS and Markdown must be in the vendored font's manifest.</summary>
public sealed partial class IconManifestTests
{
    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Bevel.slnx")) &&
               !Directory.Exists(Path.Combine(dir.FullName, "docs", "Bevel.Docs"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Repo root not found.");
    }

    private static string Docs => Path.Combine(RepoRoot(), "docs", "Bevel.Docs");

    private static HashSet<string> Manifest()
        => IconNames.Parse(File.ReadAllText(Path.Combine(Docs, "wwwroot", "fonts", "material-symbols.icons.txt")));

    private static IEnumerable<string> Files(string pattern, string sub = "")
        => Directory.EnumerateFiles(Path.Combine(Docs, sub), pattern, SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") &&
                        !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}") &&
                        !f.Contains($"{Path.DirectorySeparatorChar}vendor{Path.DirectorySeparatorChar}"));

    [GeneratedRegex("""<span class="icon[^"]*"[^>]*>([a-z0-9_]+)</span>""")]
    private static partial Regex SpanIcon();

    [GeneratedRegex("""el\("span", "icon", "([a-z0-9_]+)"\)""")]
    private static partial Regex JsIcon();

    [GeneratedRegex("""\{icon=([a-z0-9_]+)\}""")]
    private static partial Regex MdIcon();

    [GeneratedRegex("""=> "([a-z0-9_]+)",""")]
    private static partial Regex SwitchArm();

    [GeneratedRegex("""\(\s*"[A-Za-z ]+",\s*"([a-z0-9_]+)"\s*\)""")]
    private static partial Regex LabelIconTuple();

        [GeneratedRegex("""class="[^"]*\bicon\b[^"]*"[^>]*>\s*(?:\{|@)\([^"]*\?\s*"([a-z0-9_]+)"\s*:\s*"([a-z0-9_]+)"\)""")]
    private static partial Regex RazorTernary();

    [Fact]
    public void Manifest_is_sorted_and_unique()
    {
        var lines = File.ReadAllLines(Path.Combine(Docs, "wwwroot", "fonts", "material-symbols.icons.txt"))
            .Where(l => l.Length > 0).ToList();
        Assert.Equal(lines.Order(StringComparer.Ordinal).Distinct().ToList(), lines);
    }

    [Fact]
    public void Icons_used_in_sources_are_in_the_manifest()
    {
        var known = Manifest();
        var used = new List<(string File, string Name)>();
        foreach (var f in Files("*.razor").Concat(Files("*.cs", "Components")).Concat(Files("*.cs", "Data")))
        {
            var text = File.ReadAllText(f);
            foreach (var r in new[] { SpanIcon(), LabelIconTuple(), RazorTernary() })
            foreach (Match m in r.Matches(text))
            foreach (Group g in m.Groups.Cast<Group>().Skip(1))
                used.Add((f, g.Value));
        }

        foreach (var f in Files("*.cs", "Components"))
        foreach (Match m in SwitchArm().Matches(File.ReadAllText(f)))
            used.Add((f, m.Groups[1].Value));
        foreach (var f in Files("*.js", "wwwroot/js"))
        foreach (Match m in JsIcon().Matches(File.ReadAllText(f)))
            used.Add((f, m.Groups[1].Value));
        foreach (var f in Files("*.md", "Data/Docs"))
        foreach (Match m in MdIcon().Matches(File.ReadAllText(f)))
            used.Add((f, m.Groups[1].Value));

        Assert.NotEmpty(used);
        var tree = File.ReadAllText(Path.Combine(Docs, "Data", "Markdown", "Extensions", "TreeBlockExtension.cs"));
        foreach (var n in new[] { "folder_open", "folder", "data_object", "code", "description" })
            Assert.Contains($"\"{n}\"", tree);

        var missing = used.Where(u => !known.Contains(u.Name))
            .Select(u => $"{Path.GetRelativePath(Docs, u.File)}: {u.Name}").Distinct().ToList();
        Assert.True(missing.Count == 0,
            "Icons missing from wwwroot/fonts/material-symbols.icons.txt (add them, then run eng/fetch-icons.sh):\n" +
            string.Join("\n", missing));
    }
}
