using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Bevel.SocialCards.Tests;

public sealed class SocialCardMetaTests
{
    private static readonly Post Alpha = new("a", "Alpha");
    private static readonly Post Skipped = new("c", "Gamma", Skip: true);

    private sealed class Host : IAsyncDisposable
    {
        public required Microsoft.AspNetCore.Builder.WebApplication App { get; init; }
        public ValueTask DisposeAsync() => App.DisposeAsync();
    }

    private static Microsoft.AspNetCore.Builder.WebApplication Build(string? siteUrl, string pathBase, Action<BevelSocialCardOptions>? options = null, string root = "")
    {
        var b = Microsoft.AspNetCore.Builder.WebApplication.CreateBuilder();
        b.Services.AddSingleton(new Posts());
        b.Services.AddBevel(o =>
        {
            o.ExportOnStart = false;
            o.SiteUrl = siteUrl;
            o.PathBase = pathBase;
        });
        b.Services.AddBevelSocialCards(o => options?.Invoke(o));
        var app = b.Build();
        app.MapSocialCards<Post>("/cards/{Slug}.png", (Posts p) => p.Items, p => p.Skip ? null : new SocialCardData { Title = p.Title });
        app.MapSocialCard("/cards/blog.png", _ => new SocialCardData { Title = "Blog" });
        return app;
    }

    private static async Task<string> Render(Microsoft.AspNetCore.Builder.WebApplication app, Action<Dictionary<string, object?>> parameters)
    {
        var args = new Dictionary<string, object?>();
        parameters(args);
        await using var scope = app.Services.CreateAsyncScope();
        await using var r = new HtmlRenderer(scope.ServiceProvider, NullLoggerFactory.Instance);
        return await r.Dispatcher.InvokeAsync(async () => (await r.RenderComponentAsync<SocialCardMeta>(ParameterView.FromDictionary(args))).ToHtmlString());
    }

    [Fact]
    public async Task Generated_item_is_absolute_with_path_base_and_size()
    {
        await using var app = Build("https://x.io", "/bevel");
        var html = await Render(app, p => p["Item"] = Alpha);
        Assert.Contains("<meta property=\"og:image\" content=\"https://x.io/bevel/cards/a.png\"", html);
        Assert.Contains("og:image:width\" content=\"1200\"", html);
        Assert.Contains("og:image:height\" content=\"630\"", html);
        Assert.Contains("og:image:type\" content=\"image/png\"", html);
        Assert.Contains("name=\"twitter:card\" content=\"summary_large_image\"", html);
        Assert.Contains("name=\"twitter:image\" content=\"https://x.io/bevel/cards/a.png\"", html);
        Assert.DoesNotContain("og:image:alt", html);
    }

    [Fact]
    public async Task Skipped_item_falls_back_to_Src_without_size()
    {
        await using var app = Build("https://x.io", "/bevel");
        var html = await Render(app, p => { p["Item"] = Skipped; p["Src"] = "/img/x.png"; });
        Assert.Contains("content=\"https://x.io/bevel/img/x.png\"", html);
        Assert.DoesNotContain("og:image:width", html);
        Assert.DoesNotContain("og:image:height", html);
    }

    [Fact]
    public async Task Src_width_height_and_absolute_passthrough()
    {
        await using var app = Build("https://x.io", "/bevel");
        var html = await Render(app, p => { p["Src"] = "https://cdn.example/a.jpg"; p["Width"] = 800; p["Height"] = 400; });
        Assert.Contains("og:image\" content=\"https://cdn.example/a.jpg\"", html);
        Assert.Contains("og:image:width\" content=\"800\"", html);
        Assert.Contains("og:image:height\" content=\"400\"", html);
        Assert.Contains("og:image:type\" content=\"image/jpeg\"", html);
    }

    [Fact]
    public async Task Skipped_without_Src_or_default_emits_nothing()
    {
        await using var app = Build("https://x.io", "/bevel");
        Assert.Equal("", (await Render(app, p => p["Item"] = Skipped)).Trim());
    }

    [Fact]
    public async Task Skipped_item_uses_DefaultImage_with_size()
    {
        await using var app = Build("https://x.io", "/bevel", o =>
        {
            o.DefaultImage = "/img/default.png";
            o.DefaultImageWidth = 1200;
            o.DefaultImageHeight = 630;
        });
        var html = await Render(app, p => p["Item"] = Skipped);
        Assert.Contains("og:image\" content=\"https://x.io/bevel/img/default.png\"", html);
        Assert.Contains("og:image:width\" content=\"1200\"", html);
        Assert.Contains("og:image:height\" content=\"630\"", html);
    }

    [Fact]
    public async Task Src_beats_DefaultImage()
    {
        await using var app = Build("https://x.io", "", o => o.DefaultImage = "/img/default.png");
        var html = await Render(app, p => { p["Item"] = Skipped; p["Src"] = "/img/page.png"; });
        Assert.Contains("https://x.io/img/page.png", html);
        Assert.DoesNotContain("default.png", html);
    }

    [Fact]
    public async Task Route_gives_generated_url_with_size_and_unknown_route_falls_through()
    {
        await using var app = Build("https://x.io", "/bevel");
        var html = await Render(app, p => p["Route"] = "/cards/blog.png");
        Assert.Contains("content=\"https://x.io/bevel/cards/blog.png\"", html);
        Assert.Contains("og:image:width\" content=\"1200\"", html);

        var unknown = await Render(app, p => { p["Route"] = "/cards/nope.png"; p["Src"] = "/img/x.png"; });
        Assert.Contains("https://x.io/bevel/img/x.png", unknown);
        Assert.DoesNotContain("og:image:width", unknown);
    }

    [Fact]
    public async Task Item_and_Route_together_throw()
    {
        await using var app = Build("https://x.io", "");
        await Assert.ThrowsAsync<InvalidOperationException>(() => Render(app, p => { p["Item"] = Alpha; p["Route"] = "/cards/blog.png"; }));
    }

    [Fact]
    public async Task Relative_without_SiteUrl_and_twitter_card_only_with_image()
    {
        await using var app = Build(null, "/bevel");
        var html = await Render(app, p => p["Item"] = Alpha);
        Assert.Contains("og:image\" content=\"/bevel/cards/a.png\"", html);
        Assert.DoesNotContain("https://", html);
        var none = await Render(app, p => p["Item"] = Skipped);
        Assert.DoesNotContain("twitter:card", none);
    }

    [Fact]
    public async Task Alt_is_html_encoded()
    {
        await using var app = Build("https://x.io", "");
        var html = await Render(app, p => { p["Item"] = Alpha; p["Alt"] = "A \"quoted\" <b>&"; });
        Assert.DoesNotContain("<b>", html);
        Assert.Contains("og:image:alt\" content=\"A &quot;quoted&quot; &lt;b&gt;&amp;\"", html);
    }

    [Fact]
    public async Task Src_with_special_characters_is_encoded()
    {
        await using var app = Build("https://x.io", "");
        var html = await Render(app, p => p["Src"] = "/img/a.png?x=1&y=\"2\"");
        Assert.DoesNotContain("y=\"2\"", html);
        Assert.Contains("x=1&amp;y=", html);
    }

    [Fact]
    public async Task Renders_inside_a_real_bevel_page_head_on_export()
    {
        var ct = TestContext.Current.CancellationToken;
        var root = Path.Combine(Path.GetTempPath(), "bevel-sc-meta-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "wwwroot"));
        try
        {
            var b = Microsoft.AspNetCore.Builder.WebApplication.CreateBuilder(new Microsoft.AspNetCore.Builder.WebApplicationOptions
                { ContentRootPath = root, WebRootPath = Path.Combine(root, "wwwroot") });
            b.Services.AddSingleton(new Posts());
            b.Services.AddBevel(o =>
            {
                o.ExportOnStart = false;
                o.OutputPath = Path.Combine(root, "out");
                o.SiteUrl = "https://x.io";
                o.PathBase = "/bevel";
            });
            b.Services.AddBevelSocialCards(o => o.MaxParallelism = 2);
            await using var app = b.Build();
            app.MapSocialCards<Post>("/cards/{Slug}.png", (Posts p) => p.Items, p => p.Skip ? null : new SocialCardData { Title = p.Title });
            app.MapStatic<MetaPostPage>("/posts/{Slug}", (Posts p) => p.Items);
            await app.ExportStaticSiteAsync(cancellationToken: ct);

            var html = await File.ReadAllTextAsync(Directory.GetFiles(Path.Combine(root, "out", "posts"), "*.html", SearchOption.AllDirectories).Order().First(), ct);
            Assert.Contains("<head>", html);
            Assert.Contains("og:image\" content=\"https://x.io/bevel/cards/a.png\"", html);
            Assert.Contains("twitter:card", html);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }
}

public sealed class MetaPostPage : ComponentBase
{
    [Parameter] public Post Post { get; set; } = default!;

    protected override void BuildRenderTree(Microsoft.AspNetCore.Components.Rendering.RenderTreeBuilder b)
    {
        b.OpenElement(0, "html");
        b.OpenElement(1, "head");
        b.OpenComponent<SocialCardMeta>(2);
        b.AddComponentParameter(3, nameof(SocialCardMeta.Item), Post);
        b.CloseComponent();
        b.CloseElement();
        b.OpenElement(4, "body");
        b.AddContent(5, Post.Title);
        b.CloseElement();
        b.CloseElement();
    }
}
