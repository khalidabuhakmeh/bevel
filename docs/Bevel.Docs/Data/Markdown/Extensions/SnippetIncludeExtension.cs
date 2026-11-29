using System.Text.RegularExpressions;
using Markdig;
using Markdig.Parsers;
using Markdig.Renderers;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Bevel.Docs.Data.Markdown.Extensions;

/// <summary>
///     <c>&lt;&lt;&lt; @/samples/X/Program.cs#region-name {3-5} title="x" showLineNumbers</c> on its own line includes a
///     repo file (or a named region) as a code block. Codes: DOCS025 bad syntax/path, DOCS026 missing file, DOCS027 missing region.
/// </summary>
public sealed class SnippetIncludeExtension : IDocsMarkdownExtension
{
    // Runs first so blocks pulled in by `render` includes are processed by every other extension (alerts, badges, tabs, code blocks, xrefs).
    public int Order => 0;

    public void Setup(MarkdownPipelineBuilder pipeline)
    {
        if (!pipeline.BlockParsers.Contains<SnippetParser>()) pipeline.BlockParsers.Insert(0, new SnippetParser());
    }

    public void Setup(MarkdownPipeline pipeline, IMarkdownRenderer renderer)
    {
    }

    /// <summary>One <c>&lt;&lt;&lt;</c> line, captured at parse time (paragraph lines are gone after inline parsing).</summary>
    private sealed class SnippetBlock(BlockParser parser) : LeafBlock(parser)
    {
        public string Text { get; set; } = "";
    }

    private sealed class SnippetParser : BlockParser
    {
        public SnippetParser() => OpeningCharacters = ['<'];

        public override BlockState TryOpen(BlockProcessor processor)
        {
            if (processor.IsCodeIndent) return BlockState.None;
            var text = processor.Line.ToString().Trim();
            if (!text.StartsWith("<<<", StringComparison.Ordinal)) return BlockState.None;
            processor.NewBlocks.Push(new SnippetBlock(this)
                { Text = text, Line = processor.LineIndex, Column = processor.Column });
            return BlockState.BreakDiscard;
        }
    }

    public void Process(MarkdownDocument document, DocsRenderContext context)
    {
        // Rendered includes can bring in more `<<<` lines; a few rounds cover nested includes without looping on self-includes.
        var seen = new HashSet<SnippetBlock>();
        for (var round = 0; round < 4; round++)
        {
            var blocks = document.Descendants<SnippetBlock>().Where(b => b.Parent is not null && seen.Add(b)).ToList();
            if (blocks.Count == 0) break;
            foreach (var block in blocks)
            {
                if (block.Parent is null) continue;
                if (RenderRegex().IsMatch(block.Text))
                {
                    IncludeRendered(block, context);
                    continue;
                }

                CodeBlockExtension.Replace(block, Include(block.Text, context, block.Line) ?? "");
            }
        }
    }

    private const string RepoBlobBase = "https://github.com/khalidabuhakmeh/bevel/blob/main/";
    private const string RepoRawBase = "https://raw.githubusercontent.com/khalidabuhakmeh/bevel/main/";

    private static readonly Lazy<MarkdownPipeline> RenderPipeline =
        new(() => DocsMarkdown.CreatePipeline(DocsMarkdown.DiscoverExtensions()));

    /// <summary>
    ///     <c>&lt;&lt;&lt; @/CHANGELOG.md render</c>: parses the file as Markdown and inserts its blocks in place of the line. The
    ///     first H1 is dropped, other H1s become H2 (included H2 stays H2), relative links point at the repo on GitHub, relative
    ///     images at raw.githubusercontent.com. The file is parsed with the full docs pipeline and this extension runs first, so every other extension processes the inserted blocks. The file is a build input via <c>ReadFile</c>.
    /// </summary>
    private static void IncludeRendered(SnippetBlock block, DocsRenderContext ctx)
    {
        var m = LineRegex().Match(block.Text);
        if (!m.Success || m.Groups["meta"].Value.Trim() != "render")
        {
            ctx.Error("DOCS025",
                "A rendered include must look like '<<< @/path/File.md render' (optionally '#region'); no other options.",
                block.Line);
            return;
        }

        var path = m.Groups["path"].Value;
        var rel = path[2..];
        if (rel.Length == 0 || rel.Split('/', '\\').Any(static p => p == ".."))
        {
            ctx.Error("DOCS025", $"Include path '{path}' must stay inside the repository.", block.Line);
            return;
        }

        string text;
        try
        {
            text = ctx.ReadFile(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException
                                      or ArgumentException)
        {
            ctx.Error("DOCS026", $"Cannot read include file '{path}': {e.Message}", block.Line);
            return;
        }

        if (m.Groups["region"].Success)
        {
            var extracted = ExtractRegion(text.Replace("\r\n", "\n").Split('\n').ToList(), m.Groups["region"].Value,
                out var error);
            if (extracted is null)
            {
                ctx.Error("DOCS027", error!, block.Line);
                return;
            }

            text = string.Join('\n', extracted);
        }

        var included = Markdig.Markdown.Parse(text, RenderPipeline.Value);
        var directory = rel.Contains('/') ? rel[..rel.LastIndexOf('/')] : "";
        foreach (var link in included.Descendants<LinkInline>())
            link.Url = RewriteUrl(link.Url, directory, link.IsImage);

        var first = true;
        foreach (var heading in included.Descendants<HeadingBlock>().ToList())
        {
            if (first && heading.Level == 1)
            {
                heading.Parent!.Remove(heading);
                first = false;
                continue;
            }

            first = false;
            if (heading.Level < 2) heading.Level = 2;
        }

        var parent = block.Parent!;
        var index = parent.IndexOf(block);
        parent.RemoveAt(index);
        var blocks = included.ToList();
        included.Clear();
        foreach (var b in blocks) parent.Insert(index++, b);
    }

    /// <summary>Makes a link in an included repo file work on the site: relative paths become GitHub URLs. Everything else is kept.</summary>
    public static string? RewriteUrl(string? url, string directory, bool isImage)
    {
        if (string.IsNullOrEmpty(url) || url[0] is '#' or '/' || url.Contains("://") ||
            url.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase)
            || url.StartsWith("xref:", StringComparison.OrdinalIgnoreCase) ||
            url.StartsWith("//", StringComparison.Ordinal))
            return url;
        var parts = new List<string>(directory.Length == 0 ? [] : directory.Split('/'));
        var cut = url.IndexOfAny(['#', '?']);
        var tail = cut < 0 ? "" : url[cut..];
        foreach (var segment in (cut < 0 ? url : url[..cut]).Split('/'))
        {
            if (segment is "" or ".") continue;
            if (segment == "..")
            {
                if (parts.Count == 0) return url;
                parts.RemoveAt(parts.Count - 1);
            }
            else parts.Add(segment);
        }

        return (isImage ? RepoRawBase : RepoBlobBase) + string.Join('/', parts) + tail;
    }

    private static readonly Regex RenderRegexRx = new(@"^<<<\s+@/\S+\s+render\s*$");
    private static Regex RenderRegex() => RenderRegexRx;

    private static string? Include(string line, DocsRenderContext ctx, int bodyLine)
    {
        var m = LineRegex().Match(line);
        if (!m.Success)
        {
            ctx.Error("DOCS025", "Snippet include must look like '<<< @/path/File.cs#region {3-5} title=\"x\"'.",
                bodyLine);
            return null;
        }

        var path = m.Groups["path"].Value;
        var region = m.Groups["region"].Success ? m.Groups["region"].Value : null;
        var rel = path[2..];
        if (rel.Length == 0 || rel.Split('/', '\\').Any(static p => p == ".."))
        {
            ctx.Error("DOCS025", $"Snippet path '{path}' must stay inside the repository.", bodyLine);
            return null;
        }

        string text;
        try
        {
            text = ctx.ReadFile(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException
                                      or ArgumentException)
        {
            ctx.Error("DOCS026", $"Cannot read snippet file '{path}': {e.Message}", bodyLine);
            return null;
        }

        var lines = text.Replace("\r\n", "\n").Split('\n').ToList();
        if (region is not null)
        {
            var extracted = ExtractRegion(lines, region, out var error);
            if (extracted is null)
            {
                ctx.Error("DOCS027", error!, bodyLine);
                return null;
            }

            lines = extracted;
        }
        else
        {
            if (lines.Count > 0 && lines[^1].Length == 0) lines.RemoveAt(lines.Count - 1);
            // A whole-file include shows the file as a reader would write it, without our region markers.
            lines = StripMarkers(lines);
        }

        var options = CodeBlockHtml.Parse(LanguageFor(rel), m.Groups["meta"].Value, lines.Count, ctx, bodyLine,
            "DOCS025");
        if (options is null) return null;
        options = options with { Title = options.Title ?? rel };
        return CodeBlockHtml.Render(options, lines);
    }

    public static List<string>? ExtractRegion(List<string> lines, string name, out string? error)
    {
        error = null;
        var start = lines.FindIndex(l => Marker(l) is { IsEnd: false } mk && mk.Name == name);
        if (start < 0)
        {
            error = $"Region '{name}' not found.";
            return null;
        }

        var depth = 0;
        for (var i = start + 1; i < lines.Count; i++)
        {
            var (isEnd, n) = Marker(lines[i]);
            if (n is null) continue;
            if (!isEnd)
            {
                depth++;
                continue;
            }

            if (n == name && depth == 0)
            {
                var body = StripMarkers(lines.Skip(start + 1).Take(i - start - 1).ToList());
                return Dedent(body);
            }

            depth = Math.Max(0, depth - 1);
        }

        error = $"Region '{name}' has no matching end marker.";
        return null;
    }

    /// <summary>
    ///     Removes region marker lines. Formatters such as Rider put a blank line on each side of a marker; when a marker
    ///     sits between blank lines, those blank lines go with it, so stripping a nested region never leaves a gap.
    /// </summary>
    public static List<string> StripMarkers(List<string> lines)
    {
        var result = new List<string>(lines.Count);
        for (var i = 0; i < lines.Count; i++)
        {
            if (Marker(lines[i]).Name is null)
            {
                result.Add(lines[i]);
                continue;
            }

            var blankBefore = result.Count > 0 && string.IsNullOrWhiteSpace(result[^1]);
            var next = i + 1;
            while (next < lines.Count && string.IsNullOrWhiteSpace(lines[next]) && Marker(lines[next]).Name is null) next++;
            var blankAfter = next > i + 1;
            if (blankBefore && blankAfter)
            {
                // Formatter padding on both sides: drop it all (the code read as one block before the markers were added).
                while (result.Count > 0 && string.IsNullOrWhiteSpace(result[^1])) result.RemoveAt(result.Count - 1);
                i = next - 1;
            }
        }

        return result;
    }

    private static (bool IsEnd, string? Name) Marker(string line)
    {
        var m = MarkerRegex().Match(line);
        return m.Success ? (m.Groups[1].Success, m.Groups[2].Value) : (false, null);
    }

    private static List<string> Dedent(List<string> body)
    {
        while (body.Count > 0 && string.IsNullOrWhiteSpace(body[^1])) body.RemoveAt(body.Count - 1);
        while (body.Count > 0 && string.IsNullOrWhiteSpace(body[0])) body.RemoveAt(0);
        var indent = body.Where(static l => l.Trim().Length > 0).Select(static l => l.Length - l.TrimStart().Length)
            .DefaultIfEmpty(0).Min();
        return body.Select(l => l.Length >= indent ? l[indent..] : l.TrimStart()).ToList();
    }

    internal static string LanguageFor(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".cs" => "csharp", ".razor" or ".cshtml" => "razor", ".yaml" or ".yml" => "yaml", ".json" => "json",
        ".csproj" or ".props" or ".targets" or ".xml" or ".slnx" => "xml", ".md" => "markdown", ".sh" => "bash",
        ".ps1" => "powershell", ".css" => "css", ".js" => "javascript", ".html" => "html", var e => e.TrimStart('.')
    };

    private static readonly Regex LineRegexRx =
        new(@"^<<<\s+(?<path>@/[^\s#{]+)(?:#(?<region>[^\s{]+))?(?:\s+(?<meta>.*))?$");

    private static Regex LineRegex() => LineRegexRx;

    private static readonly Regex MarkerRegexRx = new(@"^\s*(?:(?://|#|<!--|@\*)\s*)?#(end)?region\s+([\w.\-]+)");
    private static Regex MarkerRegex() => MarkerRegexRx;
}
