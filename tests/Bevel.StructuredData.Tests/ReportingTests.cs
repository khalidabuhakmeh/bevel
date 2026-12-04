using System.Text.Json;
using Bevel.StructuredData;
using Bevel.StructuredData.Internal;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bevel.StructuredData.Tests;

public sealed class ReportingTests : IDisposable
{
    private const string Sentinel = "SENTINEL-HEADLINE-4417";
    private readonly string _root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "bevel-sd-rep-" + Guid.NewGuid().ToString("N"))).FullName;
    public void Dispose() { try { Directory.Delete(_root, true); } catch { /* best effort */ } }

    private sealed class FakeEnv(string root) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Development";
        public string ApplicationName { get; set; } = "t";
        public string ContentRootPath { get; set; } = root;
        public IFileProvider ContentRootFileProvider { get; set; } = null!;
    }

    private sealed class Cap<T> : ILogger<T>
    {
        public List<(LogLevel Level, string Text)> Entries { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            lock (Entries) Entries.Add((logLevel, formatter(state, exception)));
        }
    }

    private static string Page(int n) =>
        $$"""<html><head><script type="application/ld+json">{"@context":"https://schema.org","@graph":[{"@type":"Article","@id":"https://e.com/p{{n}}#article","headline":"{{Sentinel}}"}]}</script></head></html>""";

    private (StructuredDataExportStep Step, Cap<StructuredDataExportStep> Log, StructuredDataReport Report, string Out) Export(
        int pages, Action<BevelStructuredDataOptions>? cfg = null, string? output = null)
    {
        var o = output ?? Path.Combine(_root, "out");
        Directory.CreateDirectory(o);
        for (var i = 0; i < pages; i++) File.WriteAllText(Path.Combine(o, $"p{i}.html"), Page(i));
        var opts = new BevelStructuredDataOptions();
        cfg?.Invoke(opts);
        var log = new Cap<StructuredDataExportStep>();
        var report = new StructuredDataReport();
        return (new StructuredDataExportStep(Options.Create(opts), new JsonLdDocumentRules(), log, report, new FakeEnv(_root)), log, report, o);
    }

    private static Task Run(StructuredDataExportStep s, string o) => s.RunAsync(new BevelExportContext(o, "", null, [], null!, null!), CancellationToken.None);

    [Fact]
    public async Task Export_summary_logs_exactly_one_warning_with_correct_totals_and_full_report()
    {
        var (step, log, report, o) = Export(30);
        await Run(step, o);
        var warnings = log.Entries.Where(e => e.Level == LogLevel.Warning).ToList();
        var w = Assert.Single(warnings);
        Assert.Contains("BEVEL121", w.Text);
        Assert.Contains("120 recommended properties missing across 30 pages", w.Text);
        Assert.Contains("Article.author ×30", w.Text);
        Assert.Contains("Details: obj/bevel/structured-data-report.md", w.Text);
        Assert.Equal(120, log.Entries.Count(e => e.Level == LogLevel.Debug)); // per-issue only at Debug

        var snap = report.GetSnapshot();
        Assert.Equal(30, snap.Pages.Count);
        Assert.Equal(120, snap.Pages.Sum(p => p.Issues.Count));

        var dir = Path.Combine(_root, "obj", "bevel");
        var json = File.ReadAllText(Path.Combine(dir, "structured-data-report.json"));
        var md = File.ReadAllText(Path.Combine(dir, "structured-data-report.md"));
        using var doc = JsonDocument.Parse(json);
        Assert.Equal(120, doc.RootElement.GetProperty("Pages").EnumerateArray().Sum(p => p.GetProperty("Issues").GetArrayLength()));
        Assert.Contains("Google guidance checked on " + GoogleGuidance.CheckedOn, md);
        Assert.Contains("recommendations", md);
        Assert.Contains("https://e.com/p7#article", md);
        Assert.DoesNotContain("SENTINEL", json);
        Assert.DoesNotContain("SENTINEL", md);
        Assert.DoesNotContain(log.Entries, e => e.Text.Contains("SENTINEL"));
        Assert.Empty(Directory.GetFiles(o, "structured-data-report*"));
    }

    [Fact]
    public async Task Export_detailed_logs_each_issue_at_warning()
    {
        var (step, log, _, o) = Export(3, c => c.Diagnostics = StructuredDataDiagnostics.Detailed);
        await Run(step, o);
        Assert.Equal(12, log.Entries.Count(e => e.Level == LogLevel.Warning && e.Text.Contains("BEVEL121")));
    }

    [Fact]
    public async Task Export_without_advisories_logs_nothing_and_writes_no_report()
    {
        var (step, log, _, o) = Export(0);
        await Run(step, o);
        Assert.Empty(log.Entries);
        Assert.False(Directory.Exists(Path.Combine(_root, "obj")));
    }

    [Fact]
    public async Task Report_is_never_written_inside_the_export_output()
    {
        var o = Path.Combine(_root, "site");
        var (step, log, _, _) = Export(2, c => c.ReportDirectory = "site/reports", o);
        await Run(step, o);
        Assert.False(Directory.Exists(Path.Combine(o, "reports")));
        Assert.Contains(log.Entries, e => e.Level == LogLevel.Warning && e.Text.Contains("inside the export output"));
    }

    [Fact]
    public async Task Errors_still_log_individually_and_fail()
    {
        var o = Path.Combine(_root, "out");
        Directory.CreateDirectory(o);
        File.WriteAllText(Path.Combine(o, "a.html"), """<script type="application/ld+json">{bad</script>""");
        var log = new Cap<StructuredDataExportStep>();
        var step = new StructuredDataExportStep(Options.Create(new BevelStructuredDataOptions()), new JsonLdDocumentRules(), log, new StructuredDataReport(), new FakeEnv(_root));
        await Assert.ThrowsAsync<BevelStructuredDataException>(() => Run(step, o));
        Assert.Contains(log.Entries, e => e.Level == LogLevel.Error);
    }

    [Theory]
    [InlineData("../escape", false)]
    [InlineData("obj/../../escape", false)]
    [InlineData("/definitely/outside", false)]
    [InlineData("", false)]
    [InlineData(".", false)]
    [InlineData("obj/bevel", true)]
    [InlineData("reports", true)]
    public void ReportDirectory_is_confined_to_the_content_root(string dir, bool ok)
    {
        var r = new BevelStructuredDataOptionsValidator(new FakeEnv(_root)).Validate(null, new BevelStructuredDataOptions { ReportDirectory = dir });
        Assert.Equal(ok, r.Succeeded);
        if (!ok) Assert.Contains("BEVEL119", r.FailureMessage);
    }

    [Fact]
    public void Absolute_report_directory_inside_root_is_accepted()
    {
        var r = new BevelStructuredDataOptionsValidator(new FakeEnv(_root)).Validate(null, new BevelStructuredDataOptions { ReportDirectory = Path.Combine(_root, "x") });
        Assert.True(r.Succeeded);
    }

    private static IReadOnlyList<StructuredDataIssue> Adv(string id = "https://e.com/#a") =>
        [new("BEVEL121", IssueSeverity.Warning, "missing recommended property 'image'.") { NodeId = id, NodeType = "Article", Property = "image" }];

    [Fact]
    public void Live_logs_one_notice_across_many_renders_and_flushes_on_dispose()
    {
        var report = new StructuredDataReport();
        var log = new Cap<LiveReportService>();
        var svc = new LiveReportService(report, Options.Create(new BevelStructuredDataOptions()), log, new FakeEnv(_root), TimeSpan.FromHours(1));
        for (var i = 0; i < 50; i++) svc.Record("/page" + (i % 5), Adv());
        var notices = log.Entries.Where(e => e.Text.Contains("Structured data has recommendations")).ToList();
        Assert.Single(notices);
        Assert.Equal(LogLevel.Information, notices[0].Level);
        Assert.Contains("obj/bevel/structured-data-report.md", notices[0].Text);
        var file = Path.Combine(_root, "obj", "bevel", "structured-data-report.json");
        Assert.False(File.Exists(file)); // debounced, not on the render path
        svc.Dispose();
        Assert.True(File.Exists(file));
        Assert.Equal(5, JsonDocument.Parse(File.ReadAllText(file)).RootElement.GetProperty("Pages").GetArrayLength());
        Assert.Single(log.Entries); // no extra logging while updating the file
    }

    [Fact]
    public async Task Live_debounced_write_happens_without_dispose()
    {
        var svc = new LiveReportService(new StructuredDataReport(), Options.Create(new BevelStructuredDataOptions()), new Cap<LiveReportService>(), new FakeEnv(_root), TimeSpan.FromMilliseconds(30));
        svc.Record("/a", Adv());
        var file = Path.Combine(_root, "obj", "bevel", "structured-data-report.md");
        for (var i = 0; i < 100 && !File.Exists(file); i++) await Task.Delay(50);
        Assert.True(File.Exists(file));
        svc.Dispose();
    }

    [Fact]
    public void Report_replaces_a_routes_entry_and_dedupes()
    {
        var r = new StructuredDataReport();
        Assert.True(r.Replace("/a", [.. Adv(), .. Adv()]));
        Assert.Single(r.GetSnapshot().Pages[0].Issues);
        Assert.False(r.Replace("/a", Adv())); // unchanged
        Assert.True(r.Replace("/a", Adv("https://e.com/#b")));
        Assert.Equal("https://e.com/#b", r.GetSnapshot().Pages[0].Issues[0].NodeId);
        Assert.True(r.Replace("/a", []));
        Assert.Empty(r.GetSnapshot().Pages);
    }

    [Fact]
    public void Snapshot_collections_are_detached_and_immutable()
    {
        var r = new StructuredDataReport();
        r.Replace("/a", Adv());
        var s1 = r.GetSnapshot();
        Assert.False(s1.Pages is StructuredDataReportPage[]);
        Assert.Throws<NotSupportedException>(() => ((IList<StructuredDataReportPage>)s1.Pages).Clear());
        Assert.Throws<NotSupportedException>(() => ((IList<StructuredDataReportIssue>)s1.Pages[0].Issues).Add(null!));
        Assert.False(s1.Pages[0].Issues is StructuredDataReportIssue[]);
        r.Replace("/b", Adv());
        Assert.Single(s1.Pages);
        Assert.Equal(2, r.GetSnapshot().Pages.Count);
    }

    [Fact]
    public void Report_caps_routes()
    {
        var r = new StructuredDataReport();
        for (var i = 0; i < StructuredDataReport.MaxRoutes + 50; i++) r.Replace("/r" + i, Adv());
        Assert.Equal(StructuredDataReport.MaxRoutes, r.GetSnapshot().Pages.Count);
    }

    [Fact]
    public void Place_string_address_serializes_and_satisfies_the_event_rule()
    {
        var links = new FakeLinks();
        var ctx = new NodeWriteContext(links, false);
        var json = JsonLdSerializer.Serialize(NodeWriter.Write(new PlaceNode { Name = "Hall", AddressText = "1 Main St, Town" }, ctx));
        Assert.Contains("\"address\":\"1 Main St, Town\"", json);
        var ev = $$"""{"@type":"Event","@id":"https://e.com/#e","name":"E","startDate":"2026-05-01","location":{{json}}}""";
        using var doc = JsonDocument.Parse(ev);
        Assert.DoesNotContain(new JsonLdDocumentRules().Check(doc.RootElement), i => i.IsError);
        var typed = JsonLdSerializer.Serialize(NodeWriter.Write(new PlaceNode { Name = "Hall", Address = new PostalAddressNode { StreetAddress = "1 Main" }, AddressText = "ignored" }, ctx));
        Assert.Contains("PostalAddress", typed);
        Assert.DoesNotContain("ignored", typed);
    }

    private sealed class FakeLinks : ISiteLinks
    {
        public string To(object item) => throw new NotSupportedException();
        public string To<TPage>(object itemOrRouteValues) where TPage : Microsoft.AspNetCore.Components.IComponent => throw new NotSupportedException();
        public string To<TPage>() where TPage : Microsoft.AspNetCore.Components.IComponent => throw new NotSupportedException();
        public string Asset(string path) => path;
        public string AbsoluteUrl(string url) => url.StartsWith('/') ? "https://e.com" + url : url;
    }
}

public partial class GraphTests
{
    private static ArticleNode Bare(string id) => new() { Id = id, Headline = "SENTINEL-H", Url = "/a" };

    [Fact]
    public async Task Rerendering_page_records_each_issue_once_and_one_notice()
    {
        var dir = "obj/sd-test-" + Guid.NewGuid().ToString("N");
        var env = Make(cfg: o => { o.Diagnostics = StructuredDataDiagnostics.Summary; o.ReportDirectory = dir; });
        try
        {
            for (var i = 0; i < 4; i++) await Render(env, Nodes(Bare("https://example.com/a#article")));
            var snap = env.Sp.GetRequiredService<IStructuredDataReport>().GetSnapshot();
            var issues = snap.Pages.SelectMany(p => p.Issues).Where(i => i.NodeId == "https://example.com/a#article").ToList();
            Assert.Equal(issues.Count, issues.Select(i => i.Code + i.Property).Distinct().Count());
            Assert.Contains(issues, i => i is { Code: "BEVEL121", Property: "image" });
            Assert.Single(env.Logs.Lines, l => l.Contains("Structured data has recommendations"));
            Assert.DoesNotContain(env.Logs.Lines, l => l.StartsWith("Warning") && l.Contains("BEVEL121"));
            // Debug-level per-issue output is filtered by the default logging level, so only the notice is visible here.
        }
        finally
        {
            await env.Sp.DisposeAsync();
            try { Directory.Delete(Path.GetFullPath(dir), true); } catch { /* best effort */ }
        }
    }

    [Fact]
    public async Task Detailed_mode_logs_each_issue_at_warning_in_live_render()
    {
        var dir = "obj/sd-test-" + Guid.NewGuid().ToString("N");
        var env = Make(cfg: o => o.ReportDirectory = dir); // Make defaults to Detailed
        try
        {
            await Render(env, Nodes(Bare("https://example.com/a#article")));
            Assert.Contains(env.Logs.Lines, l => l.StartsWith("Warning") && l.Contains("BEVEL121"));
        }
        finally
        {
            await env.Sp.DisposeAsync();
            try { Directory.Delete(Path.GetFullPath(dir), true); } catch { /* best effort */ }
        }
    }
}
