using System.Text.Json;
using System.Text.RegularExpressions;
using Bevel.StructuredData.Components;
using Bevel.StructuredData.Internal;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Sections;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SD = Bevel.StructuredData.StructuredDataNode;

namespace Bevel.StructuredData.Tests;

public partial class GraphTests
{
    private sealed class Links(LayoutSettings cfg) : ISiteLinks
    {
        public string To(object item) => throw new NotSupportedException();
        public string To<TPage>(object itemOrRouteValues) where TPage : IComponent => throw new NotSupportedException();
        public string To<TPage>() where TPage : IComponent => throw new NotSupportedException();
        public string Asset(string path) => path;
        public string AbsoluteUrl(string url) => url.StartsWith('/') ? "https://example.com" + cfg.PathBase + url : url;
    }

    private sealed class Export(bool on) : IExportModeDetector { public bool IsExportMode { get; } = on; }

    private sealed class CaptureProvider : ILoggerProvider
    {
        public List<string> Lines { get; } = [];
        /// <summary>Every string structured-log argument plus exception messages, for leak/forgery assertions.</summary>
        public List<string> Args { get; } = [];
        public ILogger CreateLogger(string categoryName) => new L(this);
        public void Dispose() { }
        private sealed class L(CaptureProvider p) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
            public bool IsEnabled(LogLevel logLevel) => true;
            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                lock (p.Lines)
                {
                    p.Lines.Add(logLevel + " " + formatter(state, exception));
                    if (state is IEnumerable<KeyValuePair<string, object?>> kv)
                        foreach (var a in kv) if (a.Value is string v) p.Args.Add(v);
                    if (exception is not null) p.Args.Add(exception.ToString());
                }
            }
        }
    }

    /// <summary>Layout: scope around html, StructuredData in head, head outlet, body.</summary>
    private sealed class TestLayout : LayoutComponentBase
    {
        [Inject] public LayoutSettings Cfg { get; set; } = default!;
        protected override void BuildRenderTree(RenderTreeBuilder b)
        {
            void Html(RenderTreeBuilder x)
            {
                x.OpenElement(0, "html"); x.OpenElement(1, "head");
                x.OpenComponent<Components.StructuredData>(2); if (Cfg.Nonce is not null) x.AddComponentParameter(3, "Nonce", Cfg.Nonce); x.CloseComponent();
                if (Cfg.TwoStructuredData) { x.OpenComponent<Components.StructuredData>(4); x.CloseComponent(); }
                x.OpenComponent<SectionOutlet>(5); x.AddComponentParameter(6, "SectionName", "head"); x.CloseComponent();
                x.CloseElement();
                x.OpenElement(7, "body"); x.AddContent(8, Body); x.CloseElement(); x.CloseElement();
            }
            if (Cfg.Scope)
            {
                b.OpenComponent<StructuredDataScope>(0);
                b.AddAttribute(1, "ChildContent", (RenderFragment)Html);
                b.CloseComponent();
            }
            else Html(b);
        }
    }

    // Per-environment (per-test) layout state, injected into TestLayout: no statics, so tests are safe to run in parallel.
    private sealed class LayoutSettings { public string? Nonce, PathBase = ""; public bool Scope = true, TwoStructuredData; }

    private sealed class Env
    {
        public LayoutSettings Layout = new();
        public ServiceProvider Sp = default!;
        public CaptureProvider Logs = new();
    }

    private static Env Make(bool export = false, Action<BevelStructuredDataOptions>? cfg = null, string? siteUrl = "https://example.com", IJsonLdDocumentRules? rules = null, Action<IServiceCollection>? services = null)
    {
        var env = new Env();
        var s = new ServiceCollection();
        s.AddLogging(l => l.AddProvider(env.Logs));
        s.Configure<BevelOptions>(o => o.SiteUrl = siteUrl);
        s.AddBevelStructuredData(o => { o.SiteName = "Site"; o.OrganizationName = "Acme"; o.Diagnostics = StructuredDataDiagnostics.Detailed; cfg?.Invoke(o); });
        s.AddScoped<ISiteLinks, Links>();
        s.AddSingleton(env.Layout);
        s.Replace(ServiceDescriptor.Singleton<IExportModeDetector>(new Export(export)));
        if (rules is not null) s.Replace(ServiceDescriptor.Singleton(rules));
        services?.Invoke(s);
        env.Sp = s.BuildServiceProvider();
        return env;
    }

    private static async Task<string> Render(Env env, RenderFragment page, Type? layout = null)
    {
        return await RenderRaw(env, page, layout);
    }

    private static async Task<string> RenderRaw(Env env, RenderFragment page, Type? layout = null)
    {
        await using var scope = env.Sp.CreateAsyncScope();
        await using var r = new HtmlRenderer(scope.ServiceProvider, scope.ServiceProvider.GetRequiredService<ILoggerFactory>());
        return await r.Dispatcher.InvokeAsync(async () => (await r.RenderComponentAsync<LayoutView>(ParameterView.FromDictionary(new Dictionary<string, object?>
        {
            ["Layout"] = layout ?? typeof(TestLayout),
            ["ChildContent"] = page,
        }))).ToHtmlString());
    }

    private static RenderFragment Nodes(params SD[] nodes) => b =>
    {
        foreach (var n in nodes)
        {
            b.OpenComponent<Components.StructuredDataNode>(0);
            b.AddComponentParameter(1, "Node", n);
            b.CloseComponent();
        }
    };

    private static RenderFragment InHead(params SD[] nodes) => b =>
    {
        b.OpenComponent<SectionContent>(0);
        b.AddComponentParameter(1, "SectionName", "head");
        b.AddComponentParameter(2, "ChildContent", Nodes(nodes));
        b.CloseComponent();
    };

    private static List<JsonElement> Graph(string html)
    {
        var m = Regex.Matches(html, "<script type=\"application/ld\\+json\"[^>]*>(.*?)</script>", RegexOptions.Singleline);
        Assert.Single(m);
        var root = JsonDocument.Parse(m[0].Groups[1].Value).RootElement.Clone();
        Assert.Equal("https://schema.org", root.GetProperty("@context").GetString());
        return root.GetProperty("@graph").EnumerateArray().ToList();
    }

    private static ArticleNode Article(string id = "/a#article", string? headline = "H") => new() { Id = id, Headline = headline, Url = "/a" };

    [Fact]
    public async Task One_script_with_site_and_page_nodes_and_auto_refs()
    {
        var env = Make();
        var html = await Render(env, Nodes(Article(), new BreadcrumbNode { Id = "/a#breadcrumb", Items = [new("Home", "/"), new("A")] }));
        var g = Graph(html);
        Assert.Equal(["WebSite", "Organization", "Article", "BreadcrumbList"], g.Select(n => n.GetProperty("@type").GetString()));
        Assert.Contains("<script type=\"application/ld+json\" data-bevel-structured-data>", html); // literal +
        var art = g[2];
        Assert.Equal("https://example.com/#website", art.GetProperty("isPartOf").GetProperty("@id").GetString());
        Assert.Equal("https://example.com/#organization", art.GetProperty("publisher").GetProperty("@id").GetString());
        Assert.Equal("https://example.com/#organization", g[0].GetProperty("publisher").GetProperty("@id").GetString());
        var ids = g.Select(n => n.GetProperty("@id").GetString()).ToHashSet();
        Assert.Contains("https://example.com/#website", ids);
        Assert.Contains("https://example.com/#organization", ids);
    }

    [Fact]
    public async Task Explicit_publisher_is_not_overridden_and_head_section_nodes_register()
    {
        var env = Make();
        var a = Article() with { Publisher = new NodeRef("https://example.com/#person-x") };
        var g = Graph(await Render(env, InHead(a)));
        Assert.Equal("https://example.com/#person-x", g[2].GetProperty("publisher").GetProperty("@id").GetString());
    }

    [Fact]
    public async Task Consecutive_renders_do_not_leak()
    {
        var env = Make();
        var g1 = Graph(await Render(env, Nodes(Article("/a#article", "first"))));
        var g2 = Graph(await Render(env, Nodes(Article("/b#article", "second"))));
        var g3 = Graph(await Render(env, Nodes()));
        Assert.Equal("first", g1[2].GetProperty("headline").GetString());
        Assert.Equal(3, g2.Count);
        Assert.Equal("second", g2[2].GetProperty("headline").GetString());
        Assert.Equal(["WebSite", "Organization"], g3.Select(n => n.GetProperty("@type").GetString()));
    }

    [Fact]
    public async Task Identical_duplicates_collapse()
    {
        var env = Make();
        var g = Graph(await Render(env, Nodes(Article(), Article())));
        Assert.Single(g, n => n.GetProperty("@type").GetString() == "Article");
        Assert.DoesNotContain(env.Logs.Lines, l => l.Contains("BEVEL122"));
    }

    [Fact]
    public async Task Conflicting_duplicate_logs_error_live_and_keeps_first()
    {
        var env = Make();
        var g = Graph(await Render(env, Nodes(Article(headline: "one"), Article(headline: "two"))));
        Assert.Equal("one", g.Single(n => n.GetProperty("@type").GetString() == "Article").GetProperty("headline").GetString());
        Assert.Single(env.Logs.Lines, l => l.StartsWith("Error") && l.Contains("BEVEL122"));
    }

    [Fact]
    public async Task Conflicting_duplicate_throws_in_export()
    {
        var env = Make(export: true);
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => Render(env, Nodes(Article(headline: "one"), Article(headline: "two"))));
        Assert.Contains("BEVEL122", Find(ex).Code);
    }

    private static BevelStructuredDataException Find(Exception e)
    {
        for (Exception? x = e; x is not null; x = x.InnerException)
            if (x is BevelStructuredDataException b) return b;
        throw new Xunit.Sdk.XunitException("no BevelStructuredDataException in " + e);
    }

    [Fact]
    public async Task Site_nodes_off_and_no_page_nodes_means_no_script()
    {
        var env = Make(cfg: o => o.IncludeSiteNodesOnEveryPage = false);
        var html = await Render(env, Nodes());
        Assert.DoesNotContain("<script", html);
        var html2 = await Render(env, Nodes(Article()));
        Assert.Equal(["Article"], Graph(html2).Select(n => n.GetProperty("@type").GetString()));
    }

    [Fact]
    public async Task Missing_SiteUrl_renders_nothing_live_and_throws_in_export()
    {
        var live = Make(siteUrl: null);
        Assert.DoesNotContain("<script", await Render(live, Nodes(Article())));
        Assert.Contains(live.Logs.Lines, l => l.Contains("BEVEL118"));
        var export = Make(export: true, siteUrl: null);
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => Render(export, Nodes(Article())));
        Assert.Equal("BEVEL118", Find(ex).Code);
    }

    [Fact]
    public async Task Node_without_graph_warns_once_and_renders_nothing()
    {
        var env = Make();
        env.Layout.Scope = false;
        var html = await RenderRaw(env, Nodes(Article()));
        await RenderRaw(env, Nodes(Article()));
        Assert.Contains("<script", html); // site nodes via the StructuredData-owned graph
        Assert.DoesNotContain("\"Article\"", html);
        Assert.Single(env.Logs.Lines, l => l.Contains("BEVEL120") && l.Contains("found no graph"));
    }

    [Fact]
    public async Task Two_StructuredData_warns()
    {
        var env = Make();
        env.Layout.TwoStructuredData = true;
        await RenderRaw(env, Nodes(Article()));
        Assert.Contains(env.Logs.Lines, l => l.StartsWith("Warning") && l.Contains("More than one <StructuredData />"));
    }

    [Fact]
    public async Task Nonce_passes_through()
    {
        var env = Make();
        env.Layout.Nonce = "abc\"d";
        Assert.Contains("<script type=\"application/ld+json\" data-bevel-structured-data nonce=\"abc&quot;d\">", await RenderRaw(env, Nodes()));
    }

    [Fact]
    public async Task ImageResolver_fills_missing_image_with_absolute_url()
    {
        object? seen = null;
        var env = Make(cfg: o => o.ImageResolver = (_, item) => { seen = item; return "/cards/a.png"; });
        var item = new { Slug = "a" };
        var page = (RenderFragment)(b =>
        {
            b.OpenComponent<Components.StructuredDataNode>(0);
            b.AddComponentParameter(1, "Node", Article());
            b.AddComponentParameter(2, "Item", item);
            b.CloseComponent();
            b.OpenComponent<Components.StructuredDataNode>(3);
            b.AddComponentParameter(4, "Node", new EventNode { Id = "/e#event", Name = "E", StartDate = new DateOnly(2026, 1, 1), OnlineUrl = "https://example.com/live", AttendanceMode = EventAttendanceMode.Online });
            b.AddComponentParameter(5, "Item", item);
            b.CloseComponent();
        });
        var g = Graph(await Render(env, page));
        Assert.Same(item, seen);
        Assert.Equal("https://example.com/cards/a.png", g.Single(n => n.GetProperty("@type").GetString() == "Article").GetProperty("image").GetString());
        Assert.Equal("https://example.com/cards/a.png", g.Single(n => n.GetProperty("@type").GetString() == "Event").GetProperty("image").GetString());
    }

    [Fact]
    public async Task ImageResolver_does_not_override_explicit_image_and_needs_item()
    {
        var calls = 0;
        var env = Make(cfg: o => o.ImageResolver = (_, _) => { calls++; return "/x.png"; });
        var withImg = Article() with { Images = ["https://cdn.test/own.png"] };
        var g = Graph(await Render(env, (RenderFragment)(b =>
        {
            b.OpenComponent<Components.StructuredDataNode>(0); b.AddComponentParameter(1, "Node", withImg); b.AddComponentParameter(2, "Item", new object()); b.CloseComponent();
        })));
        Assert.Equal("https://cdn.test/own.png", g[2].GetProperty("image").GetString());
        var g2 = Graph(await Render(env, Nodes(Article("/z#article"))));
        Assert.False(g2[2].TryGetProperty("image", out _));
        Assert.Equal(0, calls);
    }

    [Fact]
    public async Task ImageResolver_exception_live_warns_without_message_and_export_throws()
    {
        var thrower = (Action<BevelStructuredDataOptions>)(o => o.ImageResolver = (_, _) => throw new InvalidOperationException("SECRET-VALUE"));
        var live = Make(cfg: thrower);
        var item = new object();
        RenderFragment Page() => b => { b.OpenComponent<Components.StructuredDataNode>(0); b.AddComponentParameter(1, "Node", Article()); b.AddComponentParameter(2, "Item", item); b.CloseComponent(); };
        Graph(await Render(live, Page()));
        Assert.Contains(live.Logs.Lines, l => l.Contains("InvalidOperationException"));
        Assert.DoesNotContain(live.Logs.Lines, l => l.Contains("SECRET-VALUE"));
        var export = Make(export: true, cfg: thrower);
        await Assert.ThrowsAnyAsync<Exception>(() => Render(export, Page()));
    }

    [Fact]
    public async Task Adversarial_strings_stay_inert_and_round_trip()
    {
        var evil = "</script><img src=x onerror=alert(1)>&\u2028\r\n\"'";
        var env = Make(cfg: o => { o.SiteName = evil; o.OrganizationName = evil; });
        var html = await Render(env, Nodes(Article(headline: evil)));
        // The package script carries extra attributes (data-bevel-structured-data, optional nonce), so match any attributes.
        var script = Regex.Match(html, "<script\\b[^>]*type=\"application/ld\\+json\"[^>]*>(.*?)</script>", RegexOptions.Singleline).Groups[1].Value;
        Assert.NotEmpty(script);
        Assert.DoesNotContain('<', script);
        Assert.DoesNotContain('>', script);
        Assert.Single(Regex.Matches(html, "<script", RegexOptions.IgnoreCase));
        var g = Graph(html);
        Assert.Equal(evil, g[0].GetProperty("name").GetString());
        Assert.Equal(evil, g[2].GetProperty("headline").GetString());
    }

    [Fact]
    public async Task Logs_have_no_raw_line_breaks_or_content_values_and_dedupe()
    {
        var evil = "SECRET\r\nINJECT";
        var rules = new FixedRules(new StructuredDataIssue("BEVEL121", IssueSeverity.Warning, "Missing a recommended property."));
        var env = Make(rules: rules);
        var node = new ArticleNode { Id = "/a#article", Headline = evil, Url = "/a", Extra = new Dictionary<string, object?> { ["@id"] = "x" } };
        for (var i = 0; i < 3; i++) await Render(env, Nodes(node));
        Assert.NotEmpty(env.Logs.Lines);
        Assert.All(env.Logs.Lines, l => { Assert.DoesNotContain('\r', l); Assert.DoesNotContain('\n', l); Assert.DoesNotContain("SECRET", l); });
        Assert.Single(env.Logs.Lines, l => l.Contains("BEVEL121"));
        Assert.Single(env.Logs.Lines, l => l.Contains("BEVEL120"));
    }

    [Fact]
    public async Task Rules_errors_fail_export_and_log_live()
    {
        var rules = new FixedRules(new StructuredDataIssue("BEVEL120", IssueSeverity.Error, "Malformed."));
        var live = Make(rules: rules);
        Graph(await Render(live, Nodes(Article()))); // still renders
        Assert.Single(live.Logs.Lines, l => l.StartsWith("Error") && l.Contains("BEVEL120"));
        var export = Make(export: true, rules: rules);
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => Render(export, Nodes(Article())));
        Assert.Equal("BEVEL120", Find(ex).Code);
    }

    [Fact]
    public void Graph_raises_Changed_only_on_real_add()
    {
        var g = new StructuredDataGraph();
        var n = 0; g.Changed += () => n++;
        var a = Article();
        g.Add(a); g.Add(a); g.Add(null!);
        Assert.Equal(1, n);
        g.Add(Article());
        Assert.Equal(2, n);
        Assert.Equal(2, g.Nodes.Count);
    }

    private sealed class FixedRules(params StructuredDataIssue[] issues) : IJsonLdDocumentRules
    {
        public IEnumerable<StructuredDataIssue> Check(JsonElement root) => issues;
    }
}
