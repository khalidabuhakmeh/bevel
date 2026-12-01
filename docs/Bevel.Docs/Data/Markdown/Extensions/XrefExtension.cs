// DOCS033: unresolved xref. Syntax: [[BEVEL012]], <xref:uid>, [text](xref:uid).
// uids: page uid (front matter `uid:`, default section/slug), page#heading-id, BEVELnnn codes, Set.Option (BevelOptions.PathBase, MSBuild.BevelPrebuildEnabled, BevelMarkdownOptions.WordsPerMinute, IBevelMarkdown.Render, RenderedMarkdown.Html), processor names (ExcerptProcessor).

using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Markdig;
using Markdig.Helpers;
using Markdig.Parsers;
using Markdig.Renderers;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Bevel.Docs.Data.Markdown;

/// <summary>Where an xref points and what to call it when the author gave no text.</summary>
public sealed record XrefTarget(string Url, string Label);

/// <summary>All resolvable uids for one page set. Built once per build (cached on the page list instance).</summary>
public sealed class XrefIndex
{
    private static readonly ConditionalWeakTable<IReadOnlyList<DocPage>, XrefIndex> Cache = new();
    private static readonly Lazy<MarkdownPipeline> HeadingPipeline = new(() => DocsMarkdown.CreatePipeline([]));
    private readonly Dictionary<string, XrefTarget> _targets = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyCollection<string> Uids => _targets.Keys;

    public static XrefIndex For(IReadOnlyList<DocPage> pages, DocsReference reference)
        => Cache.GetValue(pages, p => new XrefIndex(p, reference));

    /// <summary>The uid a page answers to: its front matter <c>uid</c>, else <c>section/folder/slug</c> from its URL.</summary>
    public static string UidOf(DocPage page) =>
        !string.IsNullOrWhiteSpace(page.Uid) ? page.Uid!.Trim() : page.Url.Trim('/');

    private XrefIndex(IReadOnlyList<DocPage> pages, DocsReference reference)
    {
        foreach (var page in pages)
        {
            var uid = UidOf(page);
            if (uid.Length == 0) continue;
            _targets.TryAdd(uid, new XrefTarget(page.Url, page.Title));
            // Default uid (URL path) also works when a custom uid is set.
            _targets.TryAdd(page.Url.Trim('/'), new XrefTarget(page.Url, page.Title));
            // The build supplies the headings from a full render (includes and extensions applied); the bare parse is only a fallback for isolated renders.
            foreach (var id in page.Anchors ?? HeadingIdsOf(page).ToList())
                _targets.TryAdd($"{uid}#{id.Id}", new XrefTarget($"{page.Url}#{id.Id}", id.Text));
        }

        foreach (var d in reference.Diagnostics)
            _targets.TryAdd(d.Code, new XrefTarget(d.Url, d.Code));

        foreach (var set in reference.Options)
        foreach (var o in set.Entries)
            _targets.TryAdd($"{set.Id}.{o.Name}",
                new XrefTarget($"{set.Url}#{OptionSet.AnchorFor(set.Id, o.Name)}", $"{set.Id}.{o.Name}"));

        // "Members" sets describe one type under a heading named after it: <xref:IBevelMarkdown> links to that heading.
        foreach (var set in reference.Options.Where(static s => s.Kind == "Members"))
            _targets.TryAdd(set.Id, new XrefTarget($"{set.Url}#{set.Id.ToLowerInvariant()}", set.Id));

        // "Types" sets list whole types (processors): the bare type name is a uid too, e.g. <xref:ExcerptProcessor>.
        foreach (var set in reference.Options.Where(static s => s.Kind == "Types"))
        foreach (var o in set.Entries)
            _targets.TryAdd(o.Name, new XrefTarget($"{set.Url}#{OptionSet.AnchorFor(set.Id, o.Name)}", o.Name));
    }

    public XrefTarget? Find(string uid) => _targets.GetValueOrDefault(uid);

    public IReadOnlyList<string> Nearest(string uid, int count = 3)
        => _targets.Keys.Select(k => (Key: k, Distance: Distance(k.ToLowerInvariant(), uid.ToLowerInvariant())))
            .OrderBy(static x => x.Distance).ThenBy(static x => x.Key, StringComparer.Ordinal).Take(count)
            .Select(static x => x.Key).ToList();

    private static IEnumerable<DocHeading> HeadingIdsOf(DocPage page)
    {
        var document = Markdig.Markdown.Parse(page.RawMarkdown ?? string.Empty, HeadingPipeline.Value);
        var all = new List<DocHeading>();
        HeadingIds.Assign(document);
        foreach (var heading in document.Descendants<HeadingBlock>())
            all.Add(new DocHeading(heading.Level, HeadingIds.PlainText(heading.Inline),
                Markdig.Renderers.Html.HtmlAttributesExtensions.GetAttributes(heading).Id ?? ""));
        return all.Where(static h => h.Id.Length > 0);
    }

    private static int Distance(string a, string b)
    {
        var row = new int[b.Length + 1];
        for (var j = 0; j <= b.Length; j++) row[j] = j;
        for (var i = 1; i <= a.Length; i++)
        {
            var diag = row[0];
            row[0] = i;
            for (var j = 1; j <= b.Length; j++)
            {
                var up = row[j];
                row[j] = Math.Min(Math.Min(row[j] + 1, row[j - 1] + 1), diag + (a[i - 1] == b[j - 1] ? 0 : 1));
                diag = up;
            }
        }

        return row[b.Length];
    }
}

/// <summary>Turns <c>[[uid]]</c> into a link (resolved in <see cref="XrefExtension.Process" />).</summary>
internal sealed class WikiXrefParser : InlineParser
{
    public WikiXrefParser() => OpeningCharacters = ['['];

    private static readonly Regex UidRx = new(@"^[A-Za-z0-9_][A-Za-z0-9_./#-]*$", RegexOptions.Compiled);

    public override bool Match(InlineProcessor processor, ref StringSlice slice)
    {
        if (slice.CurrentChar != '[' || slice.PeekChar() != '[') return false;
        var text = slice.Text;
        var start = slice.Start + 2;
        var end = text.IndexOf("]]", start, slice.End - start + 1, StringComparison.Ordinal);
        if (end < 0) return false;
        var uid = text.Substring(start, end - start);
        if (!UidRx.IsMatch(uid)) return false;

        var link = new LinkInline("xref:" + uid, "") { Line = processor.LineIndex, IsClosed = true };
        link.AppendChild(new LiteralInline(uid));
        processor.Inline = link;
        slice.Start = end + 2;
        return true;
    }
}

public sealed class XrefExtension : IDocsMarkdownExtension
{
    public int Order => 60;

    public void Setup(MarkdownPipelineBuilder pipeline)
    {
        if (!pipeline.InlineParsers.Contains<WikiXrefParser>())
            pipeline.InlineParsers.Insert(0, new WikiXrefParser());
    }

    public void Setup(MarkdownPipeline pipeline, IMarkdownRenderer renderer)
    {
    }

    public void Process(MarkdownDocument document, DocsRenderContext context)
    {
        // Markdig parses <xref:uid> as an AutolinkInline; turn it into a plain link so the label can change.
        foreach (var auto in document.Descendants<AutolinkInline>()
                     .Where(static a => a.Url.StartsWith("xref:", StringComparison.OrdinalIgnoreCase)).ToList())
        {
            var converted = new LinkInline(auto.Url, "") { Line = auto.Line, Column = auto.Column, IsAutoLink = true };
            converted.AppendChild(new LiteralInline(auto.Url));
            auto.ReplaceBy(converted);
        }

        XrefIndex? index = null;
        foreach (var link in document.Descendants<LinkInline>().ToList())
        {
            if (link.Url is not { } url || !url.StartsWith("xref:", StringComparison.OrdinalIgnoreCase)) continue;
            var uid = Uri.UnescapeDataString(url[5..]).Trim();
            index ??= XrefIndex.For(context.Pages, context.Reference);
            var target = index.Find(uid);
            if (target is null)
            {
                var near = string.Join(", ", index.Nearest(uid));
                context.Error("DOCS033", $"Unresolved xref '{uid}'. Nearest: {near}.", link.Line);
                link.Url = "#";
                continue;
            }

            link.Url = target.Url;
            // <xref:uid> and [[uid]] have no author text: show the uid for codes and options, the title for pages.
            if (link.FirstChild is LiteralInline { Content: var c } literal && (link.IsAutoLink || c.ToString() == uid))
            {
                literal.Content = new StringSlice(target.Label);
            }
        }
    }
}
