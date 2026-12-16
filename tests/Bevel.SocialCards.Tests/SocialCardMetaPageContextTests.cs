using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Bevel.SocialCards.Tests;

public sealed class SocialCardMetaPageContextTests
{
    private sealed class FakePage(object? item) : IBevelPageContext
    {
        public string Route => "/x";
        public string? AbsoluteUrl => null;
        public object? Item => item;
        public Type? PageType => null;
        public bool IsActive(string path, bool prefix = false) => false;
    }

    private static readonly Post Alpha = new("a", "Alpha");

    private static Microsoft.AspNetCore.Builder.WebApplication Build(bool addBevel = true)
    {
        var b = Microsoft.AspNetCore.Builder.WebApplication.CreateBuilder();
        b.Services.AddSingleton(new Posts());
        if (addBevel) b.Services.AddBevel(o => { o.ExportOnStart = false; o.SiteUrl = "https://x.io"; o.PathBase = "/bevel"; });
        b.Services.AddBevelSocialCards(o => o.DefaultImage = "/img/default.png");
        var app = b.Build();
        if (addBevel) app.MapSocialCards<Post>("/cards/{Slug}.png", (Posts p) => p.Items, p => new SocialCardData { Title = p.Title });
        return app;
    }

    private static async Task<string> Render(Microsoft.AspNetCore.Builder.WebApplication app, object? pageItem, Action<Dictionary<string, object?>>? parameters = null, bool fake = true)
    {
        var args = new Dictionary<string, object?>();
        parameters?.Invoke(args);
        await using var scope = app.Services.CreateAsyncScope();
        IServiceProvider sp = scope.ServiceProvider;
        if (fake)
        {
            sp = new Wrapper(sp, new FakePage(pageItem));
        }

        await using var r = new HtmlRenderer(sp, NullLoggerFactory.Instance);
        return await r.Dispatcher.InvokeAsync(async () => (await r.RenderComponentAsync<SocialCardMeta>(ParameterView.FromDictionary(args))).ToHtmlString());
    }

    private sealed class Wrapper(IServiceProvider inner, IBevelPageContext page) : IServiceProvider, IKeyedServiceProvider
    {
        public object? GetService(Type t) => t == typeof(IBevelPageContext) ? page : t == typeof(IServiceProvider) ? this : inner.GetService(t);
        public object? GetKeyedService(Type t, object? k) => (inner as IKeyedServiceProvider)?.GetKeyedService(t, k);
        public object GetRequiredKeyedService(Type t, object? k) => ((IKeyedServiceProvider)inner).GetRequiredKeyedService(t, k);
    }

    [Fact]
    public async Task Zero_param_uses_page_item_with_path_base_and_size()
    {
        await using var app = Build();
        var html = await Render(app, Alpha);
        Assert.Contains("content=\"https://x.io/bevel/cards/a.png\"", html);
        Assert.Contains("og:image:width\" content=\"1200\"", html);
        Assert.Contains("og:image:height\" content=\"630\"", html);
    }

    [Fact]
    public async Task Unmapped_item_and_paged_slice_fall_back_to_default_image()
    {
        await using var app = Build();
        foreach (var item in new object[] { new Unmapped(), new BevelPagedResult<Post>([Alpha], 1, 1, 1, 1) })
        {
            var html = await Render(app, item);
            Assert.Contains("https://x.io/bevel/img/default.png", html);
            Assert.DoesNotContain("cards/", html);
        }
    }

    [Fact]
    public async Task Standalone_without_AddBevel_does_not_throw()
    {
        await using var app = Build();
        var html = await Render(app, null, fake: false);
        Assert.Contains("default.png", html);
    }

    [Fact]
    public async Task Explicit_parameters_win_over_page_item()
    {
        await using var app = Build();
        var other = new Post("b", "Beta");
        Assert.Contains("cards/b.png", await Render(app, Alpha, p => p["Item"] = other));
        var src = await Render(app, Alpha, p => p["Src"] = "/img/x.png");
        Assert.Contains("/bevel/img/x.png", src);
        Assert.DoesNotContain("og:image:width", src);
        Assert.DoesNotContain("og:image:height", src);
    }

    public sealed class ZeroParamPage : ComponentBase
    {
        [Parameter] public Post Post { get; set; } = default!;

        protected override void BuildRenderTree(Microsoft.AspNetCore.Components.Rendering.RenderTreeBuilder b)
        {
            b.OpenElement(0, "html");
            b.OpenElement(1, "head");
            b.OpenComponent<SocialCardMeta>(2);
            b.CloseComponent();
            b.CloseElement();
            b.OpenElement(3, "body");
            b.AddContent(4, Post.Title);
            b.CloseElement();
            b.CloseElement();
        }
    }

    private static WebApplication BuildSite(string root, List<Post> items)
    {
        var b = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = root, WebRootPath = Path.Combine(root, "wwwroot") });
        b.WebHost.UseTestServer();
        b.Services.AddSingleton(new Posts { Items = items });
        b.Services.AddBevel(o =>
        {
            o.ExportOnStart = false;
            o.OutputPath = Path.Combine(root, "out");
            o.SiteUrl = "https://x.io";
            o.PathBase = "/bevel";
            o.ExportParallelism = 4;
        });
        b.Services.AddBevelSocialCards(o => o.MaxParallelism = 2);
        var app = b.Build();
        app.MapSocialCards<Post>("/cards/{Slug}.png", (Posts p) => p.Items, p => new SocialCardData { Title = p.Title });
        app.MapStatic<ZeroParamPage>("/posts/{Slug}", (Posts p) => p.Items);
        return app;
    }

    [Fact]
    public async Task Zero_param_meta_on_mapped_page_live_server()
    {
        var ct = TestContext.Current.CancellationToken;
        var root = Path.Combine(Path.GetTempPath(), "bevel-sc-live-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "wwwroot"));
        try
        {
            await using var app = BuildSite(root, [new("a", "Alpha"), new("b", "Beta")]);
            await app.StartAsync(ct);
            var res = await app.GetTestClient().GetAsync("/posts/b", ct);
            res.EnsureSuccessStatusCode();
            var html = await res.Content.ReadAsStringAsync(ct);
            Assert.Contains("og:image\" content=\"https://x.io/bevel/cards/b.png\"", html);
            Assert.Contains("og:image:width\" content=\"1200\"", html);
            Assert.Contains("og:image:height\" content=\"630\"", html);
            Assert.DoesNotContain("cards/a.png", html);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public async Task Zero_param_meta_on_mapped_pages_parallel_export_has_no_cross_item_leakage()
    {
        var ct = TestContext.Current.CancellationToken;
        var root = Path.Combine(Path.GetTempPath(), "bevel-sc-par-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "wwwroot"));
        try
        {
            var items = Enumerable.Range(0, 14).Select(i => new Post($"p{i:00}", $"Title {i}")).ToList();
            await using var app = BuildSite(root, items);
            await app.ExportStaticSiteAsync(cancellationToken: ct);

            foreach (var item in items)
            {
                var file = Directory.GetFiles(Path.Combine(root, "out", "posts"), "*.html", SearchOption.AllDirectories)
                    .Single(f => Path.GetRelativePath(Path.Combine(root, "out", "posts"), f).Contains(item.Slug, StringComparison.Ordinal));
                var html = await File.ReadAllTextAsync(file, ct);
                Assert.Contains($"og:image\" content=\"https://x.io/bevel/cards/{item.Slug}.png\"", html);
                Assert.Contains("og:image:width\" content=\"1200\"", html);
                Assert.Contains("og:image:height\" content=\"630\"", html);
                foreach (var other in items.Where(o => o != item))
                    Assert.DoesNotContain($"cards/{other.Slug}.png", html);
            }
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    private sealed class Unmapped;
}
