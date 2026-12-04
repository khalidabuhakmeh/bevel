using Bevel.StructuredData.Internal;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Xunit;

namespace Bevel.StructuredData.Tests;

public sealed class DevToolsPanelTests
{
    private sealed class FakeReport(params StructuredDataReportPage[] pages) : IStructuredDataReport
    {
        public StructuredDataReportSnapshot GetSnapshot() => new(DateTimeOffset.Parse("2026-01-02T03:04:05Z"), "2026-05-01", pages);
    }

    private sealed class Env(string root) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Development";
        public string ApplicationName { get; set; } = "t";
        public string ContentRootPath { get; set; } = root;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private static StructuredDataDevToolsPanel Panel(StructuredDataReportPage[] pages, string? dir = null) =>
        new(new FakeReport(pages), Options.Create(new BevelStructuredDataOptions { ReportDirectory = dir ?? "obj/bevel" }), new Env("/srv/site"));

    private static DevToolsContext Ctx(string? path) => new() { PagePath = path, Services = new ServiceCollection().BuildServiceProvider() };

    private static StructuredDataReportIssue Issue(string sev, string code = "BEVEL1", string? id = "https://example.com/#a", string? prop = "name", string msg = "m", string? doc = "https://example.com/d") =>
        new(code, sev, id, "Article", prop, msg, doc);

    [Fact]
    public void Id_valid_and_scope_both()
    {
        var p = Panel([]);
        Assert.True(DevToolsPanelId.IsValid(p.Id));
        Assert.Equal(DevToolsPanelScope.Both, p.Scope);
    }

    [Fact]
    public void Registration_adds_panel()
    {
        var sp = new ServiceCollection().AddLogging().AddBevelStructuredData().BuildServiceProvider();
        Assert.Contains(sp.GetServices<IBevelDevToolsPanel>(), p => p.Id == "structureddata.report");
    }

    [Fact]
    public async Task Site_summary_counts_and_relative_report_path()
    {
        var r = await Panel([new("/a", [Issue("error"), Issue("warning")]), new("/b", [Issue("warning")])]).GetAsync(Ctx(null), TestContext.Current.CancellationToken);
        Assert.Equal(DevToolsPanelStatus.Error, r.Status);
        Assert.Equal(2, r.Count);
        var kv = r.Blocks.OfType<DevToolsKeyValueBlock>().Single();
        Assert.Contains(kv.Rows, x => x.Label == "Report file" && x.Value == "obj/bevel/structured-data-report.md");
        Assert.DoesNotContain("/srv/site", string.Concat(kv.Rows.Select(x => x.Value)));
        Assert.Contains(r.Blocks, b => b is DevToolsTableBlock { Title: "Pages" });
    }

    [Fact]
    public async Task Site_with_no_issues_is_ok()
    {
        var r = await Panel([]).GetAsync(Ctx(null), TestContext.Current.CancellationToken);
        Assert.Equal(DevToolsPanelStatus.Ok, r.Status);
        Assert.Equal(0, r.Count);
    }

    [Fact]
    public async Task Unsafe_report_directory_is_not_exposed()
    {
        var r = await Panel([], "../../etc").GetAsync(Ctx(null), TestContext.Current.CancellationToken);
        var kv = r.Blocks.OfType<DevToolsKeyValueBlock>().Single();
        Assert.DoesNotContain("..", kv.Rows.Single(x => x.Label == "Report file").Value);
    }

    [Theory]
    [InlineData("/posts/a")]
    [InlineData("/posts/a/")]
    [InlineData("posts/a/index.html")]
    [InlineData("posts/a.html")]
    public async Task Page_matches_live_and_export_routes(string route)
    {
        var r = await Panel([new(route, [Issue("warning"), Issue("error", "BEVEL2")]), new("/other", [Issue("error")])]).GetAsync(Ctx("/posts/a"), TestContext.Current.CancellationToken);
        Assert.Equal(2, r.Count);
        Assert.Equal(DevToolsPanelStatus.Error, r.Status);
        Assert.Equal(DevToolsFreshness.Live, r.Freshness);
        Assert.NotNull(r.AsOf);
        Assert.Single(r.Blocks.OfType<DevToolsItemListBlock>().Single().Items, x => x.Code == "BEVEL2");
    }

    [Fact]
    public async Task Page_warning_only_is_warning()
    {
        var r = await Panel([new("/a", [Issue("warning")])]).GetAsync(Ctx("/a"), TestContext.Current.CancellationToken);
        Assert.Equal(DevToolsPanelStatus.Warning, r.Status);
        Assert.Equal(1, r.Count);
    }

    [Fact]
    public async Task Page_never_checked_is_unavailable_and_asks_to_open_it()
    {
        var r = await Panel([new("/other", [Issue("error")])]).GetAsync(Ctx("/a"), TestContext.Current.CancellationToken);
        Assert.Equal(DevToolsPanelStatus.Unavailable, r.Status);
        Assert.Equal("Not checked yet", r.Summary);
        Assert.Equal(0, r.Count);
        Assert.Equal("Open this page to check its structured data.", ((DevToolsTextBlock)r.Blocks[0]).Text);
        Assert.Equal(DevToolsPageHeadVariant.Meta, Assert.IsType<DevToolsPageHeadBlock>(r.Blocks[1]).Variant);
    }

    [Fact]
    public async Task Hostile_values_are_sanitized()
    {
        var hostile = "x\n\u202E<script>https://user:pw@evil.example/p?token=SECRET#f";
        var page = new StructuredDataReportPage("/a\r\n" + hostile, [Issue("error", "C\n1", hostile, hostile, hostile, "javascript:alert(1)")]);
        var r = await Panel([page]).GetAsync(Ctx(null), TestContext.Current.CancellationToken);
        var r2 = await Panel([new("/a", page.Issues)]).GetAsync(Ctx("/a"), TestContext.Current.CancellationToken);
        foreach (var res in new[] { r, r2 })
        {
            var text = string.Concat(Flatten(res));
            Assert.DoesNotContain("SECRET", text);
            Assert.DoesNotContain("pw@", text);
            Assert.DoesNotContain("\n", text.Replace("\\n", ""));
            Assert.DoesNotContain('\u202E', text);
        }

        Assert.Null(r2.Blocks.OfType<DevToolsItemListBlock>().Single().Items[0].Link); // javascript: link dropped
    }

    private static IEnumerable<string> Flatten(DevToolsPanelResult r)
    {
        yield return r.Summary ?? "";
        foreach (var b in r.Blocks)
            switch (b)
            {
                case DevToolsKeyValueBlock kv: foreach (var x in kv.Rows) { yield return x.Label; yield return x.Value; yield return x.Href ?? ""; } break;
                case DevToolsTableBlock t: foreach (var row in t.Rows) foreach (var c in row) { yield return c.Text; yield return c.Href ?? ""; } break;
                case DevToolsBadgeListBlock bl: foreach (var x in bl.Badges) yield return x.Text; break;
                case DevToolsTextBlock tx: yield return tx.Text; break;
                case DevToolsLinkListBlock ll: foreach (var x in ll.Links) { yield return x.Text; yield return x.Href; } break;
                case DevToolsCodeBlock cb: yield return cb.Text; break;
                case DevToolsItemListBlock il:
                    foreach (var x in il.Items) { yield return x.Title; yield return x.Code ?? ""; yield return x.Text ?? ""; yield return x.Meta ?? ""; yield return x.Link?.Href ?? ""; }
                    break;
            }
    }

    [Fact]
    public async Task Rows_are_capped()
    {
        var pages = Enumerable.Range(0, 200).Select(i => new StructuredDataReportPage("/p" + i, [Issue("warning")])).ToArray();
        var r = await Panel(pages).GetAsync(Ctx(null), TestContext.Current.CancellationToken);
        Assert.Equal(50, r.Blocks.OfType<DevToolsTableBlock>().Single(t => t.Columns[0] == "Page").Rows.Count);
    }

    [Fact]
    public async Task Page_scope_is_a_stacked_item_list_with_short_message_and_relative_meta()
    {
        var google = "https://developers.google.com/search/docs/appearance/structured-data/article";
        var issue = new StructuredDataReportIssue("BEVEL121", "warning", "https://example.com/posts/a/#article", "Article", "dateModified",
            $"Article node 'https://example.com/posts/a/#article': missing recommended property 'dateModified'. See {google}", google);
        var r = await Panel([new("/posts/a", [issue])]).GetAsync(Ctx("/posts/a"), TestContext.Current.CancellationToken);
        Assert.Empty(r.Blocks.OfType<DevToolsTableBlock>());
        var item = r.Blocks.OfType<DevToolsItemListBlock>().Single().Items.Single();
        Assert.Equal("dateModified", item.Title);
        Assert.Equal("warning", item.Badge!.Text);
        Assert.Equal(DevToolsTone.Warning, item.Badge.Tone);
        Assert.Equal("BEVEL121", item.Code);
        Assert.Equal("Missing recommended property 'dateModified'.", item.Text);
        Assert.Equal("Article · #article", item.Meta);
        Assert.Equal("Guide", item.Link!.Text);
        Assert.Equal(google, item.Link.Href);
        Assert.DoesNotContain("http", item.Text + item.Meta);
    }

    private sealed class DevEnv(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "t";
        public string ContentRootPath { get; set; } = "/srv/site";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private static LiveReportService Live(string env = "Development") => new(new StructuredDataReport(),
        Options.Create(new BevelStructuredDataOptions { ReportDirectory = "" }),
        Microsoft.Extensions.Logging.Abstractions.NullLogger<LiveReportService>.Instance, new DevEnv(env), TimeSpan.FromHours(1));

    private static StructuredDataDevToolsPanel LivePanel(LiveReportService live) =>
        new(new FakeReport(), Options.Create(new BevelStructuredDataOptions()), new Env("/srv/site"), live);

    [Fact]
    public async Task Checked_page_with_nodes_and_no_issues_is_ok()
    {
        using var live = Live();
        live.Record("/", [], 3);
        var r = await LivePanel(live).GetAsync(Ctx("/"), TestContext.Current.CancellationToken);
        Assert.Equal(DevToolsPanelStatus.Ok, r.Status);
        Assert.Equal("No issues", r.Summary);
        Assert.Equal("Checked 3 structured data node(s) on this page. Nothing to fix.", ((DevToolsTextBlock)r.Blocks[0]).Text);
        Assert.IsType<DevToolsPageHeadBlock>(r.Blocks[1]);
    }

    [Fact]
    public async Task Checked_page_without_nodes_says_so_and_routes_are_normalized()
    {
        using var live = Live();
        live.Record("/docs/index.html", [], 0);
        var r = await LivePanel(live).GetAsync(Ctx("/docs/"), TestContext.Current.CancellationToken);
        Assert.Equal(DevToolsPanelStatus.Ok, r.Status);
        Assert.Equal("This page has no structured data.", ((DevToolsTextBlock)r.Blocks[0]).Text);
        Assert.IsType<DevToolsPageHeadBlock>(r.Blocks[1]);
    }

    [Fact]
    public async Task Unchecked_page_is_not_checked_yet_even_when_others_were()
    {
        using var live = Live();
        live.Record("/a", [], 2);
        var r = await LivePanel(live).GetAsync(Ctx("/b"), TestContext.Current.CancellationToken);
        Assert.Equal(DevToolsPanelStatus.Unavailable, r.Status);
        Assert.Equal("Not checked yet", r.Summary);
    }

    [Fact]
    public void Checked_routes_are_bounded_and_production_keeps_nothing()
    {
        using var live = Live();
        for (var i = 0; i < LiveReportService.MaxCheckedRoutes + 10; i++) live.Record("/p" + i, [], 1);
        Assert.Equal(LiveReportService.MaxCheckedRoutes, live.CheckedCount);
        Assert.False(live.TryGetChecked("/p0", out _));
        Assert.True(live.TryGetChecked("/p" + (LiveReportService.MaxCheckedRoutes + 9), out _));

        using var prod = Live("Production");
        prod.Record("/a", [], 1);
        Assert.Equal(0, prod.CheckedCount);
    }

    [Fact]
    public async Task Page_scope_with_issues_ends_with_the_page_head_block_and_site_scope_has_none()
    {
        var page = await Panel([new("/a", [Issue("warning")])]).GetAsync(Ctx("/a"), TestContext.Current.CancellationToken);
        Assert.IsType<DevToolsPageHeadBlock>(page.Blocks[^1]);
        var site = await Panel([new("/a", [Issue("warning")])]).GetAsync(Ctx(null), TestContext.Current.CancellationToken);
        Assert.DoesNotContain(site.Blocks, b => b is DevToolsPageHeadBlock);
    }
}
