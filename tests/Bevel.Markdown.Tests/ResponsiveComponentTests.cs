using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Bevel.Markdown.Tests;

public class ResponsiveComponentTests
{
    private static async Task<string> RenderAsync<T>(Dictionary<string, object?> p, IBevelResponsiveImages? images, bool replaceMarkdown = false)
        where T : IComponent
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddBevelMarkdown();
        if (images is not null) services.AddSingleton(images);
        if (replaceMarkdown) services.AddSingleton<IBevelMarkdown>(new Replaced());
        await using var sp = services.BuildServiceProvider();
        await using var renderer = new HtmlRenderer(sp, NullLoggerFactory.Instance);
        return await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<T>(ParameterView.FromDictionary(p))).ToHtmlString());
    }

    private const string Md = "# Top\n\n## Title\n\n![hero](/a.jpg)\n";

    [Fact]
    public async Task Fake_service_result_produces_picture()
    {
        var fake = new ResponsiveImageRenderTests.FakeImages();
        var html = await RenderAsync<MarkdownContent>(new() { ["Content"] = Md, ["ImageSizes"] = "50vw" }, fake);
        Assert.Contains("<picture><source type=\"image/webp\"", html);
        Assert.Equal("50vw", Assert.Single(fake.Calls).Sizes);
    }

    [Fact]
    public async Task OptimizeImages_false_is_byte_identical_to_no_service()
    {
        var fake = new ResponsiveImageRenderTests.FakeImages();
        var off = await RenderAsync<MarkdownContent>(new() { ["Content"] = Md, ["OptimizeImages"] = (bool?)false }, fake);
        var none = await RenderAsync<MarkdownContent>(new() { ["Content"] = Md }, null);
        Assert.Equal(none, off);
        Assert.Empty(fake.Calls);
        Assert.DoesNotContain("<picture>", off);
    }

    [Fact]
    public async Task OptimizeImages_true_without_service_is_plain()
    {
        var html = await RenderAsync<MarkdownContent>(new() { ["Content"] = Md, ["OptimizeImages"] = (bool?)true }, null);
        Assert.DoesNotContain("<picture>", html);
    }

    [Fact]
    public async Task Null_service_result_matches_no_service()
    {
        var none = await RenderAsync<MarkdownContent>(new() { ["Content"] = Md }, null);
        var html = await RenderAsync<MarkdownContent>(new() { ["Content"] = Md }, new ResponsiveImageRenderTests.FakeImages(_ => null));
        Assert.Equal(none, html);
    }

    [Fact]
    public async Task Replaced_markdown_service_uses_its_own_render_and_never_calls_images()
    {
        var fake = new ResponsiveImageRenderTests.FakeImages();
        var html = await RenderAsync<MarkdownContent>(new() { ["Content"] = Md }, fake, replaceMarkdown: true);
        Assert.Contains("<p>replaced</p>", html);
        Assert.Empty(fake.Calls);
    }

    [Fact]
    public async Task Rendered_param_wins_over_images()
    {
        var fake = new ResponsiveImageRenderTests.FakeImages();
        var html = await RenderAsync<MarkdownContent>(new() { ["Rendered"] = new RenderedMarkdown("<p>pre</p>", []) }, fake);
        Assert.Contains("<p>pre</p>", html);
        Assert.Empty(fake.Calls);
    }

    [Fact]
    public async Task Async_path_still_cascades_final_result_to_child_content()
    {
        RenderFragment child = b =>
        {
            b.OpenComponent<TableOfContents>(0);
            b.CloseComponent();
        };
        var html = await RenderAsync<MarkdownContent>(
            new() { ["Content"] = Md, ["ChildContent"] = child }, new ResponsiveImageRenderTests.FakeImages());
        Assert.Contains("<picture>", html);
        Assert.Contains("<a href=\"#title\">Title</a>", html);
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

    // ---- ordering / retry ------------------------------------------------------------------------------------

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
        public string Content = "";
        public bool? Optimize;
        public Action Invalidate = () => { };
    }

    private sealed class Host : ComponentBase
    {
        [Parameter] public State S { get; set; } = null!;

        protected override void OnInitialized() => S.Invalidate = () => InvokeAsync(StateHasChanged);

        protected override void BuildRenderTree(Microsoft.AspNetCore.Components.Rendering.RenderTreeBuilder b)
        {
            b.OpenComponent<MarkdownContent>(0);
            b.AddAttribute(1, nameof(MarkdownContent.Content), S.Content);
            b.AddAttribute(2, nameof(MarkdownContent.OptimizeImages), S.Optimize);
            b.AddAttribute(3, nameof(MarkdownContent.ChildContent), (RenderFragment)(c =>
            {
                c.OpenComponent<TableOfContents>(0);
                c.CloseComponent();
            }));
            b.CloseComponent();
        }
    }

    private static async Task<(HtmlRenderer Renderer, ServiceProvider Sp)> Start(IBevelResponsiveImages images)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddBevelMarkdown();
        services.AddSingleton(images);
        var sp = services.BuildServiceProvider();
        return (new HtmlRenderer(sp, NullLoggerFactory.Instance), sp);
    }

    [Fact]
    public async Task Stale_async_render_finishing_last_does_not_overwrite_newer_content()
    {
        var gate = new Gated();
        var (renderer, sp) = await Start(gate);
        await using var _ = sp;
        await using var __ = renderer;
        var state = new State { Content = "## One\n\n![a](/one.jpg)" };
        var root = await renderer.Dispatcher.InvokeAsync(() => renderer.BeginRenderingComponent<Host>(ParameterView.FromDictionary(new Dictionary<string, object?> { ["S"] = state })));
        Assert.Equal("/one.jpg", Assert.Single(gate.Calls).Src);

        state.Content = "## Two\n\n![b](/two.jpg)";
        await renderer.Dispatcher.InvokeAsync(() => state.Invalidate());
        Assert.Equal(2, gate.Calls.Count);

        gate.Calls[1].Done.SetResult(Gated.For("/two.jpg"));
        gate.Calls[0].Done.SetResult(Gated.For("/one.jpg"));
        await root.QuiescenceTask;
        var html = await renderer.Dispatcher.InvokeAsync(() => root.ToHtmlString());
        Assert.Contains("/set/two.jpg", html);
        Assert.DoesNotContain("/set/one.jpg", html);
        Assert.Contains(">Two</a>", html);
        Assert.DoesNotContain(">One</a>", html);
    }

    [Fact]
    public async Task Switching_to_sync_path_invalidates_in_flight_async_render()
    {
        var gate = new Gated();
        var (renderer, sp) = await Start(gate);
        await using var _ = sp;
        await using var __ = renderer;
        var state = new State { Content = "## One\n\n![a](/one.jpg)" };
        var root = await renderer.Dispatcher.InvokeAsync(() => renderer.BeginRenderingComponent<Host>(ParameterView.FromDictionary(new Dictionary<string, object?> { ["S"] = state })));
        Assert.Single(gate.Calls);

        state.Optimize = false;
        await renderer.Dispatcher.InvokeAsync(() => state.Invalidate());
        gate.Calls[0].Done.SetResult(Gated.For("/one.jpg"));
        await root.QuiescenceTask;
        var html = await renderer.Dispatcher.InvokeAsync(() => root.ToHtmlString());
        Assert.DoesNotContain("<picture>", html);
        Assert.Contains("<img src=\"/one.jpg\"", html);
        Assert.Single(gate.Calls);
    }

    [Fact]
    public async Task Failed_render_is_retried_with_identical_parameters()
    {
        var gate = new Gated();
        var (renderer, sp) = await Start(gate);
        await using var _ = sp;
        await using var __ = renderer;
        var state = new State { Content = "## One\n\n![a](/one.jpg)" };
        var root = await renderer.Dispatcher.InvokeAsync(() => renderer.BeginRenderingComponent<Host>(ParameterView.FromDictionary(new Dictionary<string, object?> { ["S"] = state })));
        gate.Calls[0].Done.SetException(new InvalidOperationException("boom"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => root.QuiescenceTask);

        // Same parameters again: must render, not be skipped as unchanged.
        await renderer.Dispatcher.InvokeAsync(() => state.Invalidate());
        Assert.Equal(2, gate.Calls.Count);
        gate.Calls[1].Done.SetResult(Gated.For("/one.jpg"));
        await Task.Yield();
        await renderer.Dispatcher.InvokeAsync(() => { });
        var html = await renderer.Dispatcher.InvokeAsync(() => root.ToHtmlString());
        Assert.Contains("/set/one.jpg", html);
    }
}
