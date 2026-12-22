using System.Text.RegularExpressions;
using Bevel.Docs.Data.Markdown;
using Bevel.Git;

namespace Bevel.Docs.Data;

/// <summary>
///     Build-time pass over <see cref="BlogPost" />: validates front matter, derives URLs and reading time, and renders
///     Markdown with <see cref="DocsMarkdown" /> so blog posts share code blocks, alerts, screenshots, and <c>xref:</c>
///     links with the docs.
///     Diagnostic codes: BLOG001 description &gt; 160 (warning), BLOG002 empty title/description,
///     BLOG003 missing publish date, BLOG004 duplicate slug/URL, BLOG005 unprocessed Markdown syntax.
/// </summary>
public sealed class BlogBuild : IDatasetProcessor<BlogPost>
{
    public const string ContentRoot = "Data/Blog/";
    public const string RepoContentPath = "docs/Bevel.Docs/Data/Blog/";
    public const int WordsPerMinute = 220;

    private static readonly Regex WordTokens = new(@"\b[\p{L}\p{N}'-]+\b", RegexOptions.Compiled,
        TimeSpan.FromSeconds(5));

    private static readonly Regex CodeFenceStrip = new(@"```[\s\S]*?```|~~~[\s\S]*?~~~", RegexOptions.Compiled,
        TimeSpan.FromSeconds(5));

    private static readonly Regex LiteralCode = new(@"<(pre|code)\b.*?</\1>",
        RegexOptions.Singleline | RegexOptions.Compiled, TimeSpan.FromSeconds(5));

    private static readonly Regex Unprocessed =
        new(@"\[!(?:NOTE|TIP|IMPORTANT|WARNING|CAUTION)\]|&lt;&lt;&lt;\s|^<<<\s|:since\[|:badge\[|<!--bevelmd:|<[A-Z][A-Za-z0-9]*(?:\s[^<>]{0,2000})?/>",
            RegexOptions.Multiline | RegexOptions.Compiled, TimeSpan.FromSeconds(5));

    private readonly BevelLoadContext _ctx;
    private readonly IGitHistory _git;

    public BlogBuild(BevelLoadContext ctx, IGitHistory git)
    {
        _ctx = ctx;
        _git = git;
    }

    public IReadOnlyList<BlogPost> Process(IReadOnlyList<BlogPost> items)
    {
        var editBase = _ctx.Configuration["Docs:RepoEditBase"];
        var docs = _ctx.Get<IReadOnlyList<DocPage>>("Docs");
        var reference = new DocsReference(
            _ctx.Get<IReadOnlyList<DiagnosticEntry>>("Diagnostics"),
            _ctx.Get<IReadOnlyList<OptionSet>>("Options"));

        return Build(items, docs, editBase, new ContextDiagnostics(_ctx), path => _ctx.ReadAllText(path), reference,
            repoPath => _git.Find("@/" + repoPath)?.LastModified);
    }

    public static IReadOnlyList<BlogPost> Build(
        IReadOnlyList<BlogPost> items,
        IReadOnlyList<DocPage> docs,
        string? repoEditBase,
        IDocsDiagnostics diagnostics,
        Func<string, string>? readFile = null,
        DocsReference? reference = null,
        Func<string, DateTimeOffset?>? modifiedOf = null)
    {
        reference ??= DocsReference.Empty;
        var editBase = string.IsNullOrWhiteSpace(repoEditBase)
            ? DocsBuild.DefaultRepoEditBase
            : repoEditBase.TrimEnd('/') + "/";

        var derived = new List<BlogPost>(items.Count);
        var seen = new Dictionary<string, BlogPost>(StringComparer.OrdinalIgnoreCase);

        foreach (var item in items)
        {
            var file = ContentRoot + item.SourcePath;
            if (string.IsNullOrWhiteSpace(item.Title))
                diagnostics.Report(true, "BLOG002", "Blog post has no title.", file, 1, 1);
            if (string.IsNullOrWhiteSpace(item.Description))
                diagnostics.Report(true, "BLOG002", "Blog post has no description.", file, 1, 1);
            if (item.Date == default)
                diagnostics.Report(true, "BLOG003", "Blog post has no date (use YYYY-MM-DD).", file, 1, 1);

            var slug = item.Slug.Trim().Trim('/');
            var url = $"/blog/{slug}/";
            var editUrl = editBase + RepoContentPath + item.SourcePath.Replace('\\', '/');
            var modified = modifiedOf?.Invoke(RepoContentPath + item.SourcePath.Replace('\\', '/'));

            var post = item with
            {
                Slug = slug,
                Url = url,
                EditUrl = editUrl,
                Modified = modified,
                ReadMinutes = EstimateReadMinutes(item.RawMarkdown),
                Tags = item.Tags?
                    .Where(static t => !string.IsNullOrWhiteSpace(t))
                    .Select(static t => t.Trim())
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList() ?? [],
            };

            if (!seen.TryAdd(post.Url, post))
                diagnostics.Report(true, "BLOG004",
                    $"Duplicate blog URL '{post.Url}': also used by '{ContentRoot}{seen[post.Url].SourcePath}'.",
                    file, 1, 1);

            derived.Add(Render(post, docs, diagnostics, readFile, reference));
        }

        return derived
            .OrderByDescending(static p => p.Date)
            .ThenBy(static p => p.Title, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static BlogPost Render(
        BlogPost post,
        IReadOnlyList<DocPage> docs,
        IDocsDiagnostics diagnostics,
        Func<string, string>? readFile,
        DocsReference reference)
    {
        var file = ContentRoot + post.SourcePath;
        var lineOffset = 0;

        if (readFile is not null)
        {
            try
            {
                var text = readFile(file).Replace("\r\n", "\n");
                var at = text.LastIndexOf(post.RawMarkdown, StringComparison.Ordinal);
                if (at > 0) lineOffset = text.AsSpan(0, at).Count('\n');
                if (post.Description.Length > DocsBuild.MaxDescriptionLength)
                {
                    var lines = text.Split('\n');
                    var line = Array.FindIndex(lines,
                        static l => l.StartsWith("description:", StringComparison.OrdinalIgnoreCase)) + 1;
                    diagnostics.Report(false, "BLOG001",
                        $"Description is {post.Description.Length} characters; keep it at {DocsBuild.MaxDescriptionLength} or fewer.",
                        file, Math.Max(line, 1), 1);
                }
            }
            catch (IOException)
            {
            }
        }
        else if (post.Description.Length > DocsBuild.MaxDescriptionLength)
        {
            diagnostics.Report(false, "BLOG001",
                $"Description is {post.Description.Length} characters; keep it at {DocsBuild.MaxDescriptionLength} or fewer.",
                file, 1, 1);
        }

        var syntheticDoc = new DocPage(
            Title: post.Title,
            Description: post.Description,
            Slug: post.Slug,
            SourcePath: post.SourcePath,
            RawMarkdown: post.RawMarkdown,
            Section: "blog",
            SectionTitle: "Blog",
            Url: post.Url);

        var context = new DocsRenderContext(syntheticDoc, docs, diagnostics, readFile)
        {
            ContentRoot = ContentRoot,
            LineOffset = lineOffset,
            Reference = reference,
        };

        var result = DocsMarkdown.Render(post.RawMarkdown, context);
        CheckUnprocessed(result.Html, file, diagnostics);

        return post with
        {
            BodyHtml = result.Html,
            Toc = result.Headings,
            Segments = result.Segments,
            LineOffset = lineOffset,
        };
    }

    private static int EstimateReadMinutes(string markdown)
    {
        var prose = CodeFenceStrip.Replace(markdown, " ");
        var words = WordTokens.Matches(prose).Count;
        return Math.Max(1, (int)Math.Ceiling(words / (double)WordsPerMinute));
    }

    private static void CheckUnprocessed(string html, string file, IDocsDiagnostics diagnostics)
    {
        var match = Unprocessed.Match(LiteralCode.Replace(html, string.Empty));
        if (match.Success)
            diagnostics.Report(true, "BLOG005",
                $"Unprocessed Markdown syntax '{match.Value.Trim()}' remains in the rendered blog post.",
                file, 1, 1);
    }

    private sealed class ContextDiagnostics(BevelLoadContext ctx) : IDocsDiagnostics
    {
        public void Report(bool isError, string code, string message, string? file, int line, int column)
            => ctx.Report(isError ? BevelSeverity.Error : BevelSeverity.Warning, code, message, file, line, column);
    }
}
