using Bevel.Docs.Data.Markdown;
using Bevel.Git;

namespace Bevel.Docs.Data;

/// <summary>Where build diagnostics go. <see cref="DocsBuild" /> adapts <see cref="BevelLoadContext" />; tests collect them.</summary>
public interface IDocsDiagnostics
{
    void Report(bool isError, string code, string message, string? file, int line, int column);
}

/// <summary>
///     The one whole-dataset pass over <see cref="DocPage" />: derives section/folder/URL/edit URL, validates, renders
///     Markdown (<see cref="DocsMarkdown" />), and computes previous/next. Diagnostic codes:
///     DOCS001 description &gt; 160 (warning), DOCS002 empty title/description, DOCS003 nested too deep,
///     DOCS004 page outside a section, DOCS005 duplicate URL, DOCS006 section or folder without <c>_index.md</c>.
/// </summary>
public sealed class DocsBuild : IDatasetProcessor<DocPage>
{
    public const string ContentRoot = "Data/Docs/";
    public const string RepoContentPath = "docs/Bevel.Docs/Data/Docs/";
    public const string DefaultRepoEditBase = "https://github.com/khalidabuhakmeh/bevel/edit/main/";
    public const int MaxDescriptionLength = 160;

    private const string DiagnosticsYmlPath = "docs/Bevel.Docs/Data/Diagnostics/diagnostics.yml";

    private readonly BevelLoadContext _ctx;
    private readonly IGitHistory _git;

    public DocsBuild(BevelLoadContext ctx, IGitHistory git)
    {
        _ctx = ctx;
        _git = git;
        // Contributors are read with the dates in one git run per folder (the rail shows them).
        _git.Request(GitFields.Contributors);
    }

    public IReadOnlyList<DocPage> Process(IReadOnlyList<DocPage> items)
    {
        var editBase = _ctx.Configuration["Docs:RepoEditBase"];
        var reference = new DocsReference(_ctx.Get<IReadOnlyList<DiagnosticEntry>>("Diagnostics"),
            _ctx.Get<IReadOnlyList<OptionSet>>("Options"));
        return Build(items, editBase, new ContextDiagnostics(_ctx), path => _ctx.ReadAllText(path), reference,
            repoPath => _git.Find("@/" + repoPath) is { } f ? (f.Created, f.LastModified) : null,
            repoPath => _git.Find("@/" + repoPath, GitFields.Dates | GitFields.Contributors)?.Contributors);
    }

    /// <summary>
    ///     Testable core. <paramref name="readFile" /> reads a content-root or <c>@/</c> path (used for line numbers and snippets).
    ///     <paramref name="dateOf" /> maps a repo-relative source path to its first and last commit dates (null: no dates).
    /// </summary>
    public static IReadOnlyList<DocPage> Build(IReadOnlyList<DocPage> items, string? repoEditBase,
        IDocsDiagnostics diagnostics, Func<string, string>? readFile = null, DocsReference? reference = null,
        Func<string, (DateTimeOffset First, DateTimeOffset Last)?>? dateOf = null,
        Func<string, IReadOnlyList<GitContributor>?>? contributorsOf = null)
    {
        reference ??= DocsReference.Empty;
        // One generated page per diagnostic code (no .md files): /reference/diagnostics/bevelNNN/.
        items = items.Concat(reference.DiagnosticPages()).ToList();
        var editBase = string.IsNullOrWhiteSpace(repoEditBase) ? DefaultRepoEditBase : repoEditBase.TrimEnd('/') + "/";
        var derived = new List<DocPage>(items.Count);
        foreach (var item in items)
            if (Derive(item, editBase, diagnostics) is { } page)
                derived.Add(page);

        derived = LinkDiagnosticLines(derived, readFile);
        if (dateOf is not null) derived = derived.Select(p => WithDates(p, dateOf)).ToList();
        if (contributorsOf is not null) derived = derived.Select(p => WithContributors(p, contributorsOf)).ToList();
        CheckUrls(derived, diagnostics);
        CheckLandings(derived, diagnostics);

        // Section titles for breadcrumbs.
        var sectionTitles = derived.Where(static p => p.Kind == DocKind.Section).ToDictionary(static p => p.Section,
            static p => p.Title, StringComparer.OrdinalIgnoreCase);
        derived = derived.Select(p => sectionTitles.TryGetValue(p.Section, out var t) ? p with { SectionTitle = t } : p)
            .ToList();

        // Previous / next along the reading order. Computed before rendering (it needs only titles and URLs) so extensions
        // can drop Related/Next links that repeat the page's own prev/next targets.
        var sequence = DocsNavigation.Sequence(derived);
        var neighbors = new Dictionary<string, (DocLink? Prev, DocLink? Next)>(StringComparer.Ordinal);
        for (var i = 0; i < sequence.Count; i++)
        {
            var prev = i > 0 ? new DocLink(sequence[i - 1].Title, sequence[i - 1].Url) : null;
            var next = i + 1 < sequence.Count ? new DocLink(sequence[i + 1].Title, sequence[i + 1].Url) : null;
            neighbors[sequence[i].SourcePath] = (prev, next);
        }

        derived = derived.Select(p => neighbors.TryGetValue(p.SourcePath, out var n) ? p with { Prev = n.Prev, Next = n.Next } : p)
            .ToList();

        // Render with the full (derived) page list available to extensions (xrefs).
        // Two passes: headings can come from extensions (rendered includes, steps, tabs), so xrefs need the real rendered Toc of every page.
        // Pass 1 renders silently to collect each page's headings; pass 2 renders for real with xrefs resolved against them.
        var silent = new NullDiagnostics();
        var withHeadings = derived
            .Select(p => p with { Anchors = Render(p, derived, silent, readFile, reference).Anchors }).ToList();
        var rendered = withHeadings.Select(p => Render(p, withHeadings, diagnostics, readFile, reference)).ToList();
        var links = rendered.ToDictionary(static p => p.SourcePath, static p => p, StringComparer.Ordinal);

        var ordered = new List<DocPage>(rendered.Count);
        ordered.AddRange(rendered.Where(static p => p.Kind == DocKind.Home));
        foreach (var (landing, sectionPages) in DocsNavigation.Sections(rendered))
        {
            ordered.Add(landing);
            foreach (var (entry, children) in DocsNavigation.Entries(sectionPages))
            {
                ordered.Add(links.GetValueOrDefault(entry.SourcePath, entry));
                ordered.AddRange(children.Select(c => links.GetValueOrDefault(c.SourcePath, c)));
            }
        }

        // Anything not reachable from a landing (only possible after an error was reported) keeps a stable place at the end.
        ordered.AddRange(rendered.Where(p => ordered.All(o => o.SourcePath != p.SourcePath)));
        return ordered;
    }

    /// <summary>The closed set of <c>labelTone</c> values. They map to <c>.nav-label--*</c> and <c>.badge--label-*</c>.</summary>
    public static readonly string[] LabelTones = ["neutral", "accent", "new", "caution", "ink"];

    public const int MaxLabelLength = 16;

    /// <summary>Derives kind, section, folder, slug, URL and edit URL from the source path. Returns null (after reporting) for unusable files.</summary>
    public static DocPage? Derive(DocPage page, string editBase, IDocsDiagnostics diagnostics)
    {
        var file = ContentRoot + page.SourcePath;
        if (string.IsNullOrWhiteSpace(page.Title))
        {
            diagnostics.Report(true, "DOCS002", "'title' is empty.", file, 1, 1);
            return null;
        }

        if (string.IsNullOrWhiteSpace(page.Description))
        {
            diagnostics.Report(true, "DOCS002", "'description' is empty.", file, 1, 1);
            return null;
        }

        if (!string.IsNullOrWhiteSpace(page.Label) && page.Label.Trim().Length > MaxLabelLength)
        {
            diagnostics.Report(true, "DOCS035",
                $"'label' is too long ({page.Label.Trim().Length} characters). Keep it to {MaxLabelLength} or fewer, such as \"Tutorial\" or \"New\".",
                file, 1, 1);
            return null;
        }

        if (!string.IsNullOrWhiteSpace(page.LabelTone) &&
            !LabelTones.Contains(page.LabelTone.Trim(), StringComparer.OrdinalIgnoreCase))
        {
            diagnostics.Report(true, "DOCS034",
                $"Unknown 'labelTone' \"{page.LabelTone}\". Use one of: {string.Join(", ", LabelTones)}.", file, 1, 1);
            return null;
        }

        page = page with
        {
            Label = string.IsNullOrWhiteSpace(page.Label) ? null : page.Label.Trim(),
            LabelTone = string.IsNullOrWhiteSpace(page.Label) ? null
                : string.IsNullOrWhiteSpace(page.LabelTone) ? "neutral" : page.LabelTone.Trim().ToLowerInvariant()
        };

        var segments = page.SourcePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var name = Path.GetFileNameWithoutExtension(segments[^1]);
        var isIndex = name.Equals("_index", StringComparison.OrdinalIgnoreCase);
        var editUrl = editBase + RepoContentPath + page.SourcePath;

        DocPage Make(string kind, string section, string folder, string slug, string url)
            => page with { Kind = kind, Section = section, Folder = folder, Slug = slug, Url = url, EditUrl = editUrl };

        if (page.SourcePath.StartsWith(DocsReference.DiagnosticsDirectory, StringComparison.Ordinal) &&
            page.RawMarkdown.StartsWith("## What it means", StringComparison.Ordinal))
            editUrl = editBase + "docs/Bevel.Docs/Data/Diagnostics/diagnostics.yml";

        switch (segments.Length)
        {
            case 1 when name.Equals("index", StringComparison.OrdinalIgnoreCase):
                return Make(DocKind.Home, "", "", "index", "/");
            case 1:
                diagnostics.Report(true, "DOCS004",
                    "Pages live in a section folder (get-started, content, ...). Only 'index.md' may sit in the Docs root.",
                    file, 1, 1);
                return null;
            case 2:
                return isIndex
                    ? Make(DocKind.Section, segments[0], "", "index", $"/{segments[0]}/")
                    : Make(DocKind.Page, segments[0], "", name, $"/{segments[0]}/{name}/");
            case 3:
                return isIndex
                    ? Make(DocKind.Folder, segments[0], segments[1], segments[1], $"/{segments[0]}/{segments[1]}/")
                    : Make(DocKind.Page, segments[0], segments[1], name, $"/{segments[0]}/{segments[1]}/{name}/");
            default:
                diagnostics.Report(true, "DOCS003",
                    "Pages can be at most two folders deep: {section}/{folder}/{page}.md.", file, 1, 1);
                return null;
        }
    }

    /// <summary>Points each generated diagnostic page's edit link at its entry in diagnostics.yml (<c>#L12</c>), when the file can be read.</summary>
    private static List<DocPage> LinkDiagnosticLines(List<DocPage> pages, Func<string, string>? readFile)
    {
        if (readFile is null || !pages.Any(static p =>
                p.EditUrl.EndsWith("Diagnostics/diagnostics.yml", StringComparison.Ordinal))) return pages;
        string[] lines;
        try
        {
            lines = readFile("Data/Diagnostics/diagnostics.yml").Replace("\r\n", "\n").Split('\n');
        }
        catch (IOException)
        {
            return pages;
        }

        return pages.Select(p =>
        {
            if (!p.EditUrl.EndsWith("Diagnostics/diagnostics.yml", StringComparison.Ordinal)) return p;
            var at = Array.FindIndex(lines,
                l => l.Trim().Equals($"- code: {p.Title}", StringComparison.OrdinalIgnoreCase));
            return at < 0 ? p : p with { EditUrl = $"{p.EditUrl}#L{at + 1}" };
        }).ToList();
    }

    /// <summary>Contributors of the page's source file (diagnostic pages: diagnostics.yml). Empty or missing history stays null.</summary>
    private static DocPage WithContributors(DocPage page, Func<string, IReadOnlyList<GitContributor>?> contributorsOf)
        => contributorsOf(RepoPathOf(page)) is { Count: > 0 } c ? page with { Contributors = c } : page;

    private static string RepoPathOf(DocPage page)
        => page.EditUrl.Contains("Diagnostics/diagnostics.yml", StringComparison.Ordinal)
            ? DiagnosticsYmlPath
            : RepoContentPath + page.SourcePath;

    /// <summary>Published = first commit date, Modified = last commit date of the page's source (diagnostic pages: diagnostics.yml).</summary>
    private static DocPage WithDates(DocPage page, Func<string, (DateTimeOffset First, DateTimeOffset Last)?> dateOf)
    {
        return dateOf(RepoPathOf(page)) is { } d ? page with { Published = d.First, Modified = d.Last } : page;
    }

    private static void CheckUrls(List<DocPage> pages, IDocsDiagnostics diagnostics)
    {
        var seen = new Dictionary<string, DocPage>(StringComparer.OrdinalIgnoreCase);
        foreach (var page in pages)
            if (!seen.TryAdd(page.Url, page))
                diagnostics.Report(true, "DOCS005",
                    $"Duplicate page URL '{page.Url}': also used by '{ContentRoot}{seen[page.Url].SourcePath}'.",
                    ContentRoot + page.SourcePath, 1, 1);
    }

    private static void CheckLandings(List<DocPage> pages, IDocsDiagnostics diagnostics)
    {
        foreach (var section in pages.Where(static p => p.Section.Length > 0).Select(static p => p.Section)
                     .Distinct(StringComparer.OrdinalIgnoreCase))
            if (!pages.Any(p =>
                    p.Kind == DocKind.Section && p.Section.Equals(section, StringComparison.OrdinalIgnoreCase)))
                diagnostics.Report(true, "DOCS006", $"Section '{section}' has no _index.md.",
                    $"{ContentRoot}{section}/_index.md", 1, 1);

        foreach (var folder in pages.Where(static p => p.Folder.Length > 0).Select(static p => (p.Section, p.Folder))
                     .Distinct())
            if (!pages.Any(p => p.Kind == DocKind.Folder && p.Section == folder.Section && p.Folder == folder.Folder))
                diagnostics.Report(true, "DOCS006", $"Folder '{folder.Section}/{folder.Folder}' has no _index.md.",
                    $"{ContentRoot}{folder.Section}/{folder.Folder}/_index.md", 1, 1);
    }

    private static DocPage Render(DocPage page, IReadOnlyList<DocPage> all, IDocsDiagnostics diagnostics,
        Func<string, string>? readFile, DocsReference reference)
    {
        var file = ContentRoot + page.SourcePath;
        if (page.SourcePath.StartsWith(DocsReference.DiagnosticsDirectory, StringComparison.Ordinal) &&
            reference.Diagnostics.Any(d => d.Slug == page.Slug))
            readFile = null; // generated from diagnostics.yml, no file on disk
        var lineOffset = 0;
        if (readFile is not null)
            try
            {
                var text = readFile(file).Replace("\r\n", "\n");
                var at = text.LastIndexOf(page.RawMarkdown, StringComparison.Ordinal);
                if (at > 0) lineOffset = text.AsSpan(0, at).Count('\n');
                if (page.Description.Length > MaxDescriptionLength)
                {
                    var lines = text.Split('\n');
                    var line = Array.FindIndex(lines,
                        static l => l.StartsWith("description:", StringComparison.OrdinalIgnoreCase)) + 1;
                    diagnostics.Report(false, "DOCS001",
                        $"Description is {page.Description.Length} characters; keep it at {MaxDescriptionLength} or fewer.",
                        file, Math.Max(line, 1), 1);
                }
            }
            catch (IOException)
            {
            }
        else if (page.Description.Length > MaxDescriptionLength)
            diagnostics.Report(false, "DOCS001",
                $"Description is {page.Description.Length} characters; keep it at {MaxDescriptionLength} or fewer.",
                file, 1, 1);

        var context = new DocsRenderContext(page, all, diagnostics, readFile)
            { LineOffset = lineOffset, Reference = reference };
        var result = DocsMarkdown.Render(page.RawMarkdown, context);
        CheckUnprocessed(result.Html, file, diagnostics);
        return page with
        {
            BodyHtml = result.Html, Toc = result.Headings, Segments = result.Segments, Anchors = result.Anchors,
            LineOffset = lineOffset
        };
    }

    private static readonly System.Text.RegularExpressions.Regex LiteralCode = new(@"<(pre|code)\b.*?</\1>",
        System.Text.RegularExpressions.RegexOptions.Singleline | System.Text.RegularExpressions.RegexOptions.Compiled,
        TimeSpan.FromSeconds(5));

    private static readonly System.Text.RegularExpressions.Regex Unprocessed =
        new(@"\[!(?:NOTE|TIP|IMPORTANT|WARNING|CAUTION)\]|&lt;&lt;&lt;\s|^<<<\s|:since\[|:badge\[|<!--bevelmd:|<[A-Z][A-Za-z0-9]*(?:\s[^<>]{0,2000})?/>",
            System.Text.RegularExpressions.RegexOptions.Multiline |
            System.Text.RegularExpressions.RegexOptions.Compiled,
            TimeSpan.FromSeconds(5));

    /// <summary>
    ///     Safety net: extension syntax that survived rendering (an alert, include, badge or component marker the pipeline did not
    ///     handle, or a component tag left as literal text) is a build error, so it never ships as literal text. Code spans and blocks are ignored (they document the syntax).
    /// </summary>
    private static void CheckUnprocessed(string html, string file, IDocsDiagnostics diagnostics)
    {
        var match = Unprocessed.Match(LiteralCode.Replace(html, string.Empty));
        if (match.Success)
            diagnostics.Report(true, "DOCS007",
                $"Unprocessed Markdown syntax '{match.Value.Trim()}' remains in the rendered page. An extension did not handle it (is it nested somewhere unsupported?).",
                file, 1, 1);
    }

    private sealed class NullDiagnostics : IDocsDiagnostics
    {
        public void Report(bool isError, string code, string message, string? file, int line, int column)
        {
        }
    }

    private sealed class ContextDiagnostics(BevelLoadContext ctx) : IDocsDiagnostics
    {
        public void Report(bool isError, string code, string message, string? file, int line, int column)
            => ctx.Report(isError ? BevelSeverity.Error : BevelSeverity.Warning, code, message, file, line, column);
    }
}
