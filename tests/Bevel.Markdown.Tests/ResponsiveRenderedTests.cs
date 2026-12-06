using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Bevel.Markdown.Tests;

/// <summary>&lt;MarkdownContent Rendered="r"/&gt; emits r exactly as given; IBevelMarkdownRenderer produces the final HTML.</summary>
public class ResponsiveRenderedTests
{
    private const string Md = "# Top\n\n## Intro\n\n![hero](hero.jpg)\n\n## Intro\n\ntext\n";

    private sealed class Gated : IBevelResponsiveImages
    {
        public List<(string Src, TaskCompletionSource<BevelResponsiveImage?> Done)> Calls { get; } = [];

        public ValueTask<BevelResponsiveImage?> PrepareAsync(BevelResponsiveImageRequest request, CancellationToken ct)
        {
            var tcs = new TaskCompletionSource<BevelResponsiveImage?>(TaskCreationOptions.RunContinuationsAsynchronously);
            Calls.Add((request.Src, tcs));
            return new ValueTask<BevelResponsiveImage?>(tcs.Task);
        }

        public ValueTask<string> RewriteMarkedHtmlAsync(string html, string? sizes, CancellationToken ct) => ValueTask.FromResult(html);

        public static BevelResponsiveImage For(string src) => new("/fb" + src, 1, 1, "/set" + src + " 1w", "1px");
    }

    private sealed class State
    {
        public RenderedMarkdown? Rendered;
        public bool? Optimize;
        public string? Sizes;
        public string? Content;
        public string? AssetBase;
        public Action Invalidate = () => { };
    }

    private sealed class Host : ComponentBase
    {
        [Parameter] public State S { get; set; } = null!;

        protected override void OnInitialized() => S.Invalidate = () => InvokeAsync(StateHasChanged);

        protected override void BuildRenderTree(RenderTreeBuilder b)
        {
            b.OpenComponent<MarkdownContent>(0);
            b.AddAttribute(1, nameof(MarkdownContent.Rendered), S.Rendered);
            b.AddAttribute(2, nameof(MarkdownContent.OptimizeImages), S.Optimize);
            b.AddAttribute(3, nameof(MarkdownContent.ImageSizes), S.Sizes);
            b.AddAttribute(4, nameof(MarkdownContent.Content), S.Content);
            b.AddAttribute(5, nameof(MarkdownContent.AssetBase), S.AssetBase);
            b.AddAttribute(6, nameof(MarkdownContent.ChildContent), (RenderFragment)(c =>
            {
                c.OpenComponent<TableOfContents>(0);
                c.CloseComponent();
            }));
            b.CloseComponent();
        }
    }

    private sealed class Env : IAsyncDisposable
    {
        public ServiceProvider Sp = null!;
        public HtmlRenderer Renderer = null!;
        public IBevelMarkdown Md => Sp.GetRequiredService<IBevelMarkdown>();

        public static Env Create(IBevelResponsiveImages? images)
        {
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddBevelMarkdown();
            if (images is not null) services.AddSingleton(images);
            var sp = services.BuildServiceProvider();
            return new Env { Sp = sp, Renderer = new HtmlRenderer(sp, NullLoggerFactory.Instance) };
        }

        public async Task<string> Html(State state)
        {
            var root = await Renderer.Dispatcher.InvokeAsync(() =>
                Renderer.BeginRenderingComponent<Host>(ParameterView.FromDictionary(new Dictionary<string, object?> { ["S"] = state })));
            await root.QuiescenceTask;
            return await Renderer.Dispatcher.InvokeAsync(() => root.ToHtmlString());
        }

        public async ValueTask DisposeAsync()
        {
            await Renderer.DisposeAsync();
            await Sp.DisposeAsync();
        }
    }

    private static string Body(string html) => html[..html.IndexOf("</div>", StringComparison.Ordinal)];

    [Fact]
    public async Task Rendered_is_emitted_as_given_and_never_calls_the_service()
    {
        var fake = new ResponsiveImageRenderTests.FakeImages();
        await using var env = Env.Create(fake);
        var built = env.Md.Render(Md, "/p/");
        var cases = new (string Name, RenderedMarkdown R, bool? Opt)[]
        {
            ("built-in", built, null),
            ("optimize false", built, false),
            ("with copy", built with { Html = built.Html + "<!--c-->" }, null),
            ("hand built", new RenderedMarkdown(built.Html, built.Headings), null),
        };
        foreach (var (name, r, opt) in cases)
        {
            var html = await env.Html(new State { Rendered = r, Optimize = opt, Sizes = "1vw" });
            Assert.True(html.StartsWith("<div class=\"prose\">" + r.Html + "</div>", StringComparison.Ordinal), name);
        }

        Assert.Empty(fake.Calls);
    }

    [Fact]
    public async Task Renderer_result_shared_with_the_toc_has_final_html_and_matching_ids()
    {
        var fake = new ResponsiveImageRenderTests.FakeImages();
        await using var env = Env.Create(fake);
        var renderer = env.Sp.GetRequiredService<IBevelMarkdownRenderer>();
        var r = await renderer.RenderAsync(Md, new BevelMarkdownRenderOptions { AssetBase = "/posts/a/", ImageSizes = "50vw" }, TestContext.Current.CancellationToken);
        Assert.Equal(("/posts/a/hero.jpg", "50vw"), (Assert.Single(fake.Calls).Src, fake.Calls[0].Sizes));
        var html = await env.Html(new State { Rendered = r });
        Assert.Contains("<picture><source type=\"image/webp\"", html);
        var ids = Regex.Matches(Body(html), "<h[1-6] id=\"([^\"]+)\"").Select(m => m.Groups[1].Value).ToList();
        Assert.Equal(r.Headings.Select(h => h.Id), ids);
        foreach (var h in r.Headings.Where(h => h.Level == 2))
        {
            Assert.Contains($"<a href=\"#{h.Id}\">", html);
        }
    }

    [Fact]
    public async Task Rendered_swapped_while_a_render_is_in_flight_is_simply_the_newer_value()
    {
        await using var env = Env.Create(null);
        var state = new State { Rendered = env.Md.Render("## One") };
        var root = await env.Renderer.Dispatcher.InvokeAsync(() =>
            env.Renderer.BeginRenderingComponent<Host>(ParameterView.FromDictionary(new Dictionary<string, object?> { ["S"] = state })));
        state.Rendered = env.Md.Render("## Two");
        await env.Renderer.Dispatcher.InvokeAsync(() => state.Invalidate());
        await root.QuiescenceTask;
        var html = await env.Renderer.Dispatcher.InvokeAsync(() => root.ToHtmlString());
        Assert.Contains(">Two</a>", html);
        Assert.DoesNotContain(">One</a>", html);
    }

    [Fact]
    public async Task Content_is_ignored_when_rendered_is_supplied()
    {
        var fake = new ResponsiveImageRenderTests.FakeImages();
        await using var env = Env.Create(fake);
        var r = env.Md.Render("![a](x.jpg)", "/orig/");
        var html = await env.Html(new State { Rendered = r, Content = "![b](other.jpg)", AssetBase = "/ignored/" });
        Assert.Contains("/orig/x.jpg", html);
        Assert.Empty(fake.Calls);
    }
}
