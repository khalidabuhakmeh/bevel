using System.Text.RegularExpressions;

namespace Bevel.Docs.Tests;

/// <summary>
///     Code blocks never soft-wrap (the gutter and highlight bands assume one 26px row per source line), so a
///     long line scrolls sideways. Budget at desktop width: the content column is 640px, minus the figure's 6px
///     margin and 2x2px border = 630px, minus 20px padding each side = 590px of text. JetBrains Mono 14px
///     advances 8.4px, so 70 columns fit with no gutter; 68 leaves a margin. A <c>diff</c> block adds a 28px
///     glyph column (66 columns). <c>text</c> and <c>tree</c> blocks wrap or render elsewhere and are skipped.
/// </summary>
public sealed partial class CodeLineLengthTests
{
    private const int MaxColumns = 68;
    private const int MaxDiffColumns = 66;

    [GeneratedRegex(@"^(\s*)(`{3,}|~{3,})(.*)$")]
    private static partial Regex Fence();

    [GeneratedRegex("[0-9a-f]{40}")]
    private static partial Regex Sha();

    private static string DocsRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "Bevel"))) dir = dir.Parent;
        return Path.Combine(dir!.FullName, "docs", "Bevel.Docs", "Data");
    }

    [Fact]
    public void No_fenced_code_line_is_wider_than_the_code_block_can_show()
    {
        var root = DocsRoot();
        var files = Directory.EnumerateFiles(Path.Combine(root, "Docs"), "*.md", SearchOption.AllDirectories)
            .Append(Path.Combine(root, "Diagnostics", "diagnostics.yml"));
        var tooLong = new List<string>();
        foreach (var file in files)
        {
            var isYaml = file.EndsWith(".yml");
            var inBlock = false;
            var skip = false;
            var limit = MaxColumns;
            var strip = 0;
            var lines = File.ReadAllLines(file);
            for (var i = 0; i < lines.Length; i++)
            {
                var line = lines[i];
                if (isYaml && line.StartsWith('#')) continue;
                if (Fence().Match(line) is { Success: true } m)
                {
                    inBlock = !inBlock;
                    if (inBlock)
                    {
                        var info = m.Groups[3].Value.Trim();
                        var lang = info.Split(' ', 2)[0];
                        skip = lang is "text" or "tree" or "plaintext";
                        limit = info.Split(' ').Contains("diff") ? MaxDiffColumns : MaxColumns;
                        strip = isYaml ? m.Groups[1].Length : 0;
                    }
                    continue;
                }

                if (!inBlock || skip) continue;
                var code = line.Length >= strip ? line[strip..] : line;
                code = code.Replace("\t", "    ");
                // A pinned action SHA cannot be broken across lines.
                if (code.Length > limit && !Sha().IsMatch(code))
                    tooLong.Add($"{Path.GetRelativePath(root, file)}:{i + 1} ({code.Length} > {limit})");
            }
        }

        Assert.True(tooLong.Count == 0, "Code lines too wide:\n" + string.Join("\n", tooLong));
    }
}
