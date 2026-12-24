// Classes: file-tree (ul, aria-label); file-tree__row (li, style --depth:N) + --folder|--file|--highlight; file-tree__icon (.icon); file-tree__name; file-tree__note.
// Icons: folder, folder_open, description, data_object, code.
// Input (```tree): indentation (2 or 4 spaces per level) or ├── └── │ glyphs. Names ending in "/" are folders. A trailing "# comment" becomes a right-aligned note.
// A "*" after the name (separated by a space) highlights the row. DOCS015: empty tree.

using System.Text;
using Markdig;
using Markdig.Renderers;
using Markdig.Syntax;

namespace Bevel.Docs.Data.Markdown;

/// <summary>Turns <c>```tree</c> code blocks into a semantic file-tree list.</summary>
public sealed class TreeBlockExtension : IDocsMarkdownExtension
{
    private const string Glyphs = "\u2502\u251c\u2514\u2500|`";

    private static readonly HashSet<string> DataExts = new(StringComparer.OrdinalIgnoreCase)
        { ".json", ".yml", ".yaml", ".xml", ".csv", ".toml" };

    private static readonly HashSet<string> CodeExts = new(StringComparer.OrdinalIgnoreCase)
        { ".cs", ".razor", ".cshtml", ".csproj", ".slnx", ".sln", ".js", ".ts", ".css", ".html", ".props", ".targets" };

    public int Order => 30;

    public void Setup(MarkdownPipelineBuilder pipeline)
    {
    }

    public void Setup(MarkdownPipeline pipeline, IMarkdownRenderer renderer)
    {
    }

    public void Process(MarkdownDocument document, DocsRenderContext context)
    {
        foreach (var block in document.Descendants<FencedCodeBlock>()
                     .Where(static b => string.Equals(b.Info, "tree", StringComparison.OrdinalIgnoreCase)).ToList())
        {
            var source = block.Lines.ToString().Replace("\r\n", "\n").Split('\n').Where(static l => l.Trim().Length > 0)
                .ToList();
            if (source.Count == 0)
            {
                context.Error("DOCS015", "The ```tree block is empty.", block.Line);
                continue;
            }

            ComponentBlocks.Replace(block, [ComponentBlocks.Html(Render(source))]);
        }
    }

    internal static string Render(IReadOnlyList<string> lines)
    {
        var entries = new List<(int Depth, string Name, string? Note, bool Highlight)>();
        var hasGlyphs = lines.Any(static l => l.Any(c => Glyphs.Contains(c) && c != '|' && c != '`'));
        var indents = lines.Select(static l => l.Length - l.TrimStart(' ').Length).Where(static n => n > 0).ToList();
        var unit = hasGlyphs ? 4 : indents.Count > 0 ? indents.Min() : 2;
        foreach (var raw in lines)
        {
            var line = raw.Replace("\t", "    ");
            var prefix = 0;
            while (prefix < line.Length &&
                   (line[prefix] == ' ' || (hasGlyphs && Glyphs.Contains(line[prefix])))) prefix++;
            var rest = line[prefix..];
            string? note = null;
            var hash = rest.IndexOf(" #", StringComparison.Ordinal);
            if (hash >= 0)
            {
                note = rest[(hash + 2)..].Trim();
                rest = rest[..hash];
            }

            rest = rest.Trim();
            var highlight = false;
            if (rest.EndsWith(" *", StringComparison.Ordinal) || rest == "*")
            {
                highlight = true;
                rest = rest[..^1].TrimEnd();
            }

            entries.Add((prefix / Math.Max(unit, 1), rest, note, highlight));
        }

        var sb = new StringBuilder("<ul class=\"file-tree\" aria-label=\"File tree\" tabindex=\"0\">");
        for (var i = 0; i < entries.Count; i++)
        {
            var (depth, name, note, highlight) = entries[i];
            var folder = name.EndsWith('/');
            var hasChildren = folder && i + 1 < entries.Count && entries[i + 1].Depth > depth;
            var icon = folder ? hasChildren ? "folder_open" : "folder" : FileIcon(name);
            sb.Append("<li class=\"file-tree__row file-tree__row--").Append(folder ? "folder" : "file")
                .Append(highlight ? " file-tree__row--highlight" : "")
                .Append("\" style=\"--depth:").Append(depth).Append("\">")
                .Append("<span class=\"file-tree__icon\">").Append(ComponentBlocks.Icon(icon)).Append("</span>")
                .Append("<span class=\"file-tree__name\">").Append(ComponentBlocks.Esc(name)).Append("</span>");
            if (!string.IsNullOrEmpty(note))
                sb.Append("<span class=\"file-tree__note\">").Append(ComponentBlocks.Esc(note)).Append("</span>");
            sb.Append("</li>");
        }

        return sb.Append("</ul>").ToString();
    }

    private static string FileIcon(string name)
    {
        var ext = Path.GetExtension(name);
        return DataExts.Contains(ext) ? "data_object" : CodeExts.Contains(ext) ? "code" : "description";
    }
}
