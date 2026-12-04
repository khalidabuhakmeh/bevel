using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bevel.StructuredData.Internal;

/// <summary>
///     Validates every JSON-LD block in the exported HTML (security contract V1–V4). Read-only: never modifies output.
///     Collects all issues, logs each, then throws if any is an error.
/// </summary>
internal sealed class StructuredDataExportStep(
    IOptions<BevelStructuredDataOptions> options,
    IJsonLdDocumentRules rules,
    ILogger<StructuredDataExportStep> logger,
    StructuredDataReport? report = null,
    IHostEnvironment? env = null) : IBevelExportStep
{
    private readonly StructuredDataReport _report = report ?? new StructuredDataReport();

    private const int MaxListed = 10;

    public Task RunAsync(BevelExportContext context, CancellationToken cancellationToken)
    {
        if (!options.Value.ValidateExport) return Task.CompletedTask;

        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(context.OutputDirectory));
        var detailed = options.Value.Diagnostics == StructuredDataDiagnostics.Detailed;
        var all = new List<StructuredDataIssue>();
        _report.Clear();
        foreach (var file in new ExportFileWalker(logger).Enumerate(root))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var rel = Path.GetRelativePath(root, file.FullName);
            var fileIssues = ValidateFile(file, rel);
            // Rules can report the same finding for repeated blocks/graph passes; record and count each (page, finding) once.
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var kept = new List<StructuredDataIssue>();
            foreach (var issue in fileIssues)
            {
                if (!issue.IsError && !seen.Add($"{issue.Code}|{issue.NodeId}|{issue.NodeType}|{issue.Property}|{(issue.Property is null ? issue.Message : "")}"))
                    continue;
                all.Add(issue);
                kept.Add(issue);
                Log(issue, detailed);
            }

            _report.Replace(DiagnosticText.Safe(rel), kept);
        }

        SummarizeAdvisories(all, root, detailed);

        var errors = all.Where(i => i.Severity == IssueSeverity.Error).ToList();
        if (errors.Count == 0) return Task.CompletedTask;

        var code = errors.Select(e => e.Code).Distinct().Count() == 1 ? errors[0].Code : Diagnostics.InvalidJsonLd;
        var sb = new StringBuilder().Append(errors.Count).Append(" structured data error(s) in the exported HTML: ");
        sb.AppendJoin("; ", errors.Take(MaxListed).Select(e =>
            $"{DiagnosticText.Safe(e.File)} (block {e.Block}) {e.Code}: {e.Message}"));
        if (errors.Count > MaxListed) sb.Append("; … and ").Append(errors.Count - MaxListed).Append(" more");
        sb.Append(". Set BevelStructuredDataOptions.ValidateExport = false to skip this check.");
        throw new BevelStructuredDataException(code, sb.ToString());
    }

    private void SummarizeAdvisories(List<StructuredDataIssue> all, string outputRoot, bool detailed)
    {
        var advisory = all.Where(i => !i.IsError).ToList();
        if (advisory.Count == 0) return;
        var contentRoot = env?.ContentRootPath ?? Directory.GetCurrentDirectory();
        var dir = ReportFiles.ResolveDirectory(contentRoot, options.Value.ReportDirectory);
        string? shown = null;
        if (dir is null) { /* rejected by options validation; nothing safe to write to */ }
        else if (ReportFiles.IsUnder(dir, outputRoot) || ReportFiles.IsUnder(Path.Combine(dir, ReportFiles.MarkdownName), outputRoot))
            logger.LogWarning(Diagnostics.EventFor(Diagnostics.MissingRecommended),
                "Structured data report not written: ReportDirectory resolves inside the export output. Choose a directory outside it.");
        else
        {
            try
            {
                var skipped = ReportFiles.TryWrite(_report.GetSnapshot(), dir, contentRoot, outputRoot);
                if (skipped is null) shown = ReportFiles.DisplayPath(contentRoot, dir);
                else logger.LogWarning("Structured data report not written: {Reason}", skipped);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning("Could not write the structured data report: {Reason}", e.GetType().Name);
            }
        }

        if (detailed) return;
        var missing = advisory.Where(i => i.Code == Diagnostics.MissingRecommended).ToList();
        var multi = advisory.Count(i => i.Code == Diagnostics.MultipleEvents);
        var parts = new List<string>();
        if (missing.Count > 0)
        {
            var top = string.Join(", ", missing.GroupBy(i => $"{i.NodeType ?? "(unknown)"}.{i.Property ?? "?"}")
                .Select(g => (g.Key, N: g.Count())).OrderByDescending(x => x.N).ThenBy(x => x.Key, StringComparer.Ordinal)
                .Take(5).Select(x => $"{x.Key} ×{x.N}"));
            parts.Add($"{missing.Count} recommended properties missing across {missing.Select(i => i.File).Distinct().Count()} pages ({top})");
        }

        if (multi > 0) parts.Add($"{multi} BEVEL124 pages with multiple Event nodes");
        var code = missing.Count > 0 ? Diagnostics.MissingRecommended : Diagnostics.MultipleEvents;
        var message = string.Join("; ", parts) + (shown is null ? "." : $". Details: {shown}");
        logger.LogWarning(Diagnostics.EventFor(code), "{Diagnostic}", Diagnostics.FormatAs("warning", code, message));
    }

    private List<StructuredDataIssue> ValidateFile(FileInfo file, string rel)
    {
        var issues = new List<StructuredDataIssue>();
        StructuredDataIssue At(StructuredDataIssue i) => i with { File = rel };

        if (file.Length > JsonLdBlockScanner.MaxFileBytes)
        {
            issues.Add(At(new(Diagnostics.InvalidJsonLd, IssueSeverity.Error,
                "file too large to validate (over 16 MB).")));
            return issues;
        }

        string html;
        try { html = File.ReadAllText(file.FullName); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            issues.Add(At(new(Diagnostics.InvalidJsonLd, IssueSeverity.Error, "file could not be read for validation.")));
            return issues;
        }

        var scan = new List<StructuredDataIssue>();
        var ids = new Dictionary<string, JsonDocument>(StringComparer.Ordinal);
        var markedBlocks = 0;
        try
        {
            JsonLdBlockScanner.Scan(html, scan, (index, root, marked) =>
            {
                foreach (var r in rules.Check(root)) scan.Add(r with { Block = index });
                if (marked && ++markedBlocks == 2)
                    scan.Add(new(Diagnostics.InvalidJsonLd, IssueSeverity.Error,
                        "more than one <StructuredData /> graph on the page.") { Block = index });
                CheckDuplicateIds(root, index, ids, scan);
            });
        }
        finally
        {
            foreach (var d in ids.Values) d.Dispose();
        }

        issues.AddRange(scan.Select(At));
        return issues;
    }

    private static void CheckDuplicateIds(JsonElement root, int block, Dictionary<string, JsonDocument> ids, List<StructuredDataIssue> sink)
    {
        void Visit(JsonElement e, int depth)
        {
            if (depth > JsonLdBlockScanner.MaxDepth) return;
            if (e.ValueKind == JsonValueKind.Array)
            {
                foreach (var x in e.EnumerateArray()) Visit(x, depth + 1);
                return;
            }

            if (e.ValueKind != JsonValueKind.Object) return;
            if (e.TryGetProperty("@id", out var id) && id.ValueKind == JsonValueKind.String && e.EnumerateObject().Count() > 1)
            {
                var key = id.GetString()!;
                if (ids.TryGetValue(key, out var prev))
                {
                    if (!DeepEquals(prev.RootElement, e))
                        sink.Add(new(Diagnostics.DuplicateId, IssueSeverity.Error,
                            "the same @id appears with different content in one page.") { Block = block });
                }
                else ids[key] = JsonDocument.Parse(e.GetRawText(), new JsonDocumentOptions { MaxDepth = JsonLdBlockScanner.MaxDepth + 1 });
            }

            foreach (var p in e.EnumerateObject()) Visit(p.Value, depth + 1);
        }

        Visit(root, 0);
    }

    /// <summary>Structural equality: ignores whitespace and property order; array order matters.</summary>
    private static bool DeepEquals(JsonElement a, JsonElement b)
    {
        if (a.ValueKind != b.ValueKind) return false;
        switch (a.ValueKind)
        {
            case JsonValueKind.Object:
                var pa = a.EnumerateObject().ToList();
                if (pa.Count != b.EnumerateObject().Count()) return false;
                foreach (var p in pa)
                    if (!b.TryGetProperty(p.Name, out var bv) || !DeepEquals(p.Value, bv)) return false;
                return true;
            case JsonValueKind.Array:
                var la = a.EnumerateArray().ToList();
                var lb = b.EnumerateArray().ToList();
                if (la.Count != lb.Count) return false;
                for (var i = 0; i < la.Count; i++) if (!DeepEquals(la[i], lb[i])) return false;
                return true;
            case JsonValueKind.String: return a.GetString() == b.GetString();
            case JsonValueKind.Number: return a.GetRawText() == b.GetRawText() || (a.TryGetDecimal(out var x) && b.TryGetDecimal(out var y) && x == y);
            default: return true; // true/false/null: kind equality suffices
        }
    }

    private void Log(StructuredDataIssue i, bool detailed) =>
        logger.Log(i.Severity == IssueSeverity.Error ? LogLevel.Error : detailed ? LogLevel.Warning : LogLevel.Debug, Diagnostics.EventFor(i.Code),
            "{Severity} {Code} in '{File}' block {Block}: {Message}",
            i.Severity == IssueSeverity.Error ? "error" : "warning", i.Code, DiagnosticText.Safe(i.File), i.Block, i.Message);
}
