using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Bevel.Markdown.Tests;

/// <summary>&lt;MarkdownContent Rendered="r"/&gt; processes images when r is an untouched result of the built-in service.</summary>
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

        public static Env Create(IBevelResponsiveImages? images, bool replaceMarkdown = false)
        {
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddBevelMarkdown();
            if (images is not null) services.AddSingleton(images);
            if (replaceMarkdown) services.AddSingleton<IBevelMarkdown>(new Replaced());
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
    public async Task Builtin_result_is_reprocessed_with_origin_asset_base()
    {
        var fake = new ResponsiveImageRenderTests.FakeImages();
        await using var env = Env.Create(fake);
        var rendered = env.Md.Render(Md, "/posts/a/");
        var html = await env.Html(new State { Rendered = rendered });
        Assert.Equal("/posts/a/hero.jpg", Assert.Single(fake.Calls).Src);
        Assert.Contains("<picture><source type=\"image/webp\"", html);
        Assert.Contains("<img src=\"/sub/posts/a/hero.jpg\"", html);
    }

    [Fact]
    public async Task ImageSizes_and_author_sizes_work_on_the_rendered_path()
    {
        var fake = new ResponsiveImageRenderTests.FakeImages();
        await using var env = Env.Create(fake);
        var rendered = env.Md.Render("![a](/a.jpg) ![b](/b.jpg){sizes=\"7vw\"}", null);
        await env.Html(new State { Rendered = rendered, Sizes = "50vw" });
        Assert.Equal([("/a.jpg", "50vw"), ("/b.jpg", "7vw")], fake.Calls.Select(c => (c.Src, c.Sizes)));
    }

    [Fact]
    public async Task Off_paths_emit_the_supplied_html_and_never_call_the_service()
    {
        var fake = new ResponsiveImageRenderTests.FakeImages();
        await using var env = Env.Create(fake);
        var built = env.Md.Render(Md, "/p/");
        var cases = new (string Name, RenderedMarkdown R, bool? Opt)[]
        {
            ("optimize false", built, false),
            ("with copy", built with { Html = built.Html + "<!--c-->" }, null),
            ("hand built", new RenderedMarkdown(built.Html, built.Headings), null),
        };
        foreach (var (name, r, opt) in cases)
        {
            var html = await env.Html(new State { Rendered = r, Optimize = opt });
            Assert.True(html.StartsWith("<div class=\"prose\">" + r.Html + "</div>", StringComparison.Ordinal), name);
        }

        Assert.Empty(fake.Calls);
    }

    [Fact]
    public async Task No_service_emits_supplied_html()
    {
        await using var env = Env.Create(null);
        var built = env.Md.Render(Md, "/p/");
        var html = await env.Html(new State { Rendered = built });
        Assert.StartsWith("<div class=\"prose\">" + built.Html + "</div>", html);
    }

    [Fact]
    public async Task Result_from_a_replaced_service_is_emitted_as_is()
    {
        var fake = new ResponsiveImageRenderTests.FakeImages();
        await using var env = Env.Create(fake, replaceMarkdown: true);
        var r = env.Md.Render(Md);
        var html = await env.Html(new State { Rendered = r });
        Assert.StartsWith("<div class=\"prose\">" + r.Html + "</div>", html);
        Assert.Empty(fake.Calls);
    }

    [Theory]
    [InlineData("# T\n\n## Intro\n\ntext only")]
    [InlineData("## Intro\n\n![x](/a.jpg)")]
    public async Task No_images_or_null_results_are_byte_identical_to_rendered_html(string src)
    {
        var fake = new ResponsiveImageRenderTests.FakeImages(_ => null);
        await using var env = Env.Create(fake);
        var r = env.Md.Render(src, "/p/");
        var html = await env.Html(new State { Rendered = r });
        Assert.StartsWith("<div class=\"prose\">" + r.Html + "</div>", html);
        // ...and the plain re-render is identical too, so emitting the original is not a behaviour change.
        var again = await ((BevelMarkdown)env.Md).RenderAsync(src, "/p/", fake, null, CancellationToken.None);
        Assert.Equal(r.Html, again.Html);
    }

    [Fact]
    public async Task Toc_outside_the_content_still_links_to_ids_in_the_reprocessed_body()
    {
        var fake = new ResponsiveImageRenderTests.FakeImages();
        await using var env = Env.Create(fake);
        var original = env.Md.Render(Md, "/p/");
        var html = await env.Html(new State { Rendered = original });
        Assert.Contains("<picture>", html);
        var ids = Regex.Matches(Body(html), "<h[1-6] id=\"([^\"]+)\"").Select(m => m.Groups[1].Value).ToList();
        Assert.Equal(original.Headings.Select(h => h.Id), ids);
        foreach (var h in original.Headings.Where(h => h.Level == 2))
        {
            Assert.Contains($"<a href=\"#{h.Id}\">", html);
            Assert.Contains($"id=\"{h.Id}\"", Body(html));
        }
    }

    [Fact]
    public async Task Rendered_swapped_while_a_render_is_in_flight_keeps_the_newer_one()
    {
        var gate = new Gated();
        await using var env = Env.Create(gate);
        var first = env.Md.Render("## One\n\n![a](/one.jpg)");
        var second = env.Md.Render("## Two\n\n![b](/two.jpg)");
        var state = new State { Rendered = first };
        var root = await env.Renderer.Dispatcher.InvokeAsync(() =>
            env.Renderer.BeginRenderingComponent<Host>(ParameterView.FromDictionary(new Dictionary<string, object?> { ["S"] = state })));
        Assert.Single(gate.Calls);
        state.Rendered = second;
        await env.Renderer.Dispatcher.InvokeAsync(() => state.Invalidate());
        Assert.Equal(2, gate.Calls.Count);
        gate.Calls[1].Done.SetResult(Gated.For("/two.jpg"));
        gate.Calls[0].Done.SetResult(Gated.For("/one.jpg"));
        await root.QuiescenceTask;
        var html = await env.Renderer.Dispatcher.InvokeAsync(() => root.ToHtmlString());
        Assert.Contains("/set/two.jpg", html);
        Assert.DoesNotContain("/set/one.jpg", html);
        Assert.Contains(">Two</a>", html);
        Assert.DoesNotContain(">One</a>", html);
    }

    [Fact]
    public async Task Failed_rendered_reprocessing_is_retried_with_the_same_result()
    {
        var gate = new Gated();
        await using var env = Env.Create(gate);
        var r = env.Md.Render("## One\n\n![a](/one.jpg)");
        var state = new State { Rendered = r };
        var root = await env.Renderer.Dispatcher.InvokeAsync(() =>
            env.Renderer.BeginRenderingComponent<Host>(ParameterView.FromDictionary(new Dictionary<string, object?> { ["S"] = state })));
        gate.Calls[0].Done.SetException(new InvalidOperationException("boom"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => root.QuiescenceTask);
        await env.Renderer.Dispatcher.InvokeAsync(() => state.Invalidate());
        Assert.Equal(2, gate.Calls.Count);
        gate.Calls[1].Done.SetResult(Gated.For("/one.jpg"));
        await Task.Yield();
        await env.Renderer.Dispatcher.InvokeAsync(() => { });
        Assert.Contains("/set/one.jpg", await env.Renderer.Dispatcher.InvokeAsync(() => root.ToHtmlString()));
    }

    [Fact]
    public async Task Content_and_asset_base_are_ignored_when_rendered_is_supplied()
    {
        var fake = new ResponsiveImageRenderTests.FakeImages();
        await using var env = Env.Create(fake);
        var r = env.Md.Render("![a](x.jpg)", "/orig/");
        await env.Html(new State { Rendered = r, Content = "![b](other.jpg)", AssetBase = "/ignored/" });
        Assert.Equal("/orig/x.jpg", Assert.Single(fake.Calls).Src);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference RenderAndDrop(BevelMarkdown md)
    {
        var r = md.Render("![a](/a.jpg)");
        Assert.True(md.HasOrigin(r));
        return new WeakReference(r);
    }

    [Fact]
    public void Origin_does_not_keep_the_result_alive()
    {
        var md = (BevelMarkdown)new ServiceCollection().AddBevelMarkdown().BuildServiceProvider().GetRequiredService<IBevelMarkdown>();
        var weak = RenderAndDrop(md);
        for (var i = 0; i < 3 && weak.IsAlive; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        Assert.False(weak.IsAlive);
    }

    private sealed class Replaced : IBevelMarkdown
    {
        public Markdig.MarkdownPipeline Pipeline { get; } = new Markdig.MarkdownPipelineBuilder().Build();
        public RenderedMarkdown Render(string markdown, string? assetBase = null) => new("<p>replaced</p>", []);
        public string PlainText(string markdown) => "";
        public int WordCount(string markdown) => 0;
        public int ReadingMinutes(string markdown) => 1;
        public int ReadingMinutes(int wordCount) => 1;
        public IReadOnlyList<MarkdownHeading> Headings(string markdown) => [];
        public string Excerpt(string markdown) => "";
        public string Excerpt(string markdown, int? maxLength) => "";
        public string? FirstImage(string markdown) => null;
    }
}
