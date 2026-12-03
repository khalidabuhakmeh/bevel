using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Bevel.SocialCards.Tests;

public sealed record Doc(string Path, string Title, bool Hero = false);

public sealed class SocialCardMappingSelectionTests
{
    private static readonly Post Hello = new("hello", "Hello");
    private static readonly Post Other = new("other", "Other");

    private static readonly Posts Data = new() { Items = [Hello, Other] };

    private static WebApplication Build(Action<WebApplication> map, string? root = null)
    {
        var b = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = root ?? Path.GetTempPath() });
        b.WebHost.UseTestServer();
        b.Services.AddSingleton(Data);
        b.Services.AddBevel(o => o.ExportOnStart = false);
        b.Services.AddBevelSocialCards();
        var app = b.Build();
        map(app);
        return app;
    }

    private static async Task<string> Meta(WebApplication app, object item, string? mapping = null)
    {
        var args = new Dictionary<string, object?> { ["Item"] = item, ["Mapping"] = mapping };
        await using var scope = app.Services.CreateAsyncScope();
        await using var r = new HtmlRenderer(scope.ServiceProvider, NullLoggerFactory.Instance);
        return await r.Dispatcher.InvokeAsync(async () => (await r.RenderComponentAsync<SocialCardMeta>(ParameterView.FromDictionary(args))).ToHtmlString());
    }

    private static SocialCardData Card(Post p) => new() { Title = p.Title };

    [Fact]
    public async Task Disjoint_mappings_by_selector_each_emit_their_own_url()
    {
        await using var app = Build(a =>
        {
            a.MapSocialCards<Post>("/cards/hero/{Slug}.png", (Posts p) => p.Items, p => p.Slug == "hello" ? Card(p) : null).UseTemplate<DefaultSocialCard>();
            a.MapSocialCards<Post>("/cards/plain/{Slug}.png", (Posts p) => p.Items, p => p.Slug == "other" ? Card(p) : null);
        });
        var urls = app.Services.GetRequiredService<SocialCardUrls>();
        Assert.Equal("/cards/hero/hello.png", urls.ForItem(Hello));
        Assert.Equal("/cards/plain/other.png", urls.ForItem(Other));
        Assert.Contains("content=\"/cards/hero/hello.png\"", await Meta(app, Hello));
        Assert.Contains("content=\"/cards/plain/other.png\"", await Meta(app, Other));
    }

    [Fact]
    public async Task Disjoint_mappings_by_items_delegate_only_consider_mappings_containing_the_item()
    {
        await using var app = Build(a =>
        {
            a.MapSocialCards<Post>("/cards/a/{Slug}.png", (Posts p) => p.Items.Where(i => i.Slug == "hello"), Card);
            a.MapSocialCards<Post>("/cards/b/{Slug}.png", (Posts p) => p.Items.Where(i => i.Slug == "other"), Card);
        });
        var urls = app.Services.GetRequiredService<SocialCardUrls>();
        Assert.Equal("/cards/a/hello.png", urls.ForItem(Hello));
        Assert.Equal("/cards/b/other.png", urls.ForItem(Other));
        Assert.Null(urls.ForItem(new Post("unknown", "U")));
    }

    [Fact]
    public async Task Item_in_two_mappings_is_ambiguous_until_a_name_is_given()
    {
        await using var app = Build(a =>
        {
            a.MapSocialCards<Post>("/cards/hero/{Slug}.png", (Posts p) => p.Items, Card).WithName("hero");
            a.MapSocialCards<Post>("/cards/plain/{Slug}.png", (Posts p) => p.Items, Card).WithName("plain");
        });
        var urls = app.Services.GetRequiredService<SocialCardUrls>();
        var ex = Assert.Throws<BevelSocialCardException>(() => urls.ForItem(Hello));
        Assert.Equal("BEVEL109", ex.Code);
        Assert.Contains("'hero'", ex.Message);
        Assert.Contains("WithName", ex.Message);

        Assert.Equal("/cards/plain/hello.png", urls.ForItem(Hello, "plain"));
        Assert.Contains("content=\"/cards/hero/hello.png\"", await Meta(app, Hello, "hero"));
        Assert.Null(urls.ForItem(Hello, "nope"));
        await Assert.ThrowsAsync<BevelSocialCardException>(() => Meta(app, Hello));
    }

    [Fact]
    public async Task Items_added_after_the_first_lookup_are_picked_up()
    {
        var posts = new Posts { Items = [Hello] };
        var b = WebApplication.CreateBuilder();
        b.Services.AddSingleton(posts);
        b.Services.AddBevel(o => o.ExportOnStart = false);
        b.Services.AddBevelSocialCards();
        await using var app = b.Build();
        app.MapSocialCards<Post>("/cards/{Slug}.png", (Posts p) => p.Items, Card);
        var urls = app.Services.GetRequiredService<SocialCardUrls>();
        Assert.Null(urls.ForItem(Other));
        posts.Items = [Hello, Other];
        await Task.Delay(1100, TestContext.Current.CancellationToken);
        Assert.Equal("/cards/other.png", urls.ForItem(Other));
    }

    [Fact]
    public async Task Catch_all_token_maps_and_serves_when_the_path_value_carries_the_extension()
    {
        var ct = TestContext.Current.CancellationToken;
        var docs = new List<Doc> { new("guide/intro.png", "Intro") };
        var root = Path.Combine(Path.GetTempPath(), "bevel-sc-ca-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "wwwroot"));
        try
        {
            var b = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = root, WebRootPath = Path.Combine(root, "wwwroot") });
            b.WebHost.UseTestServer();
            b.Services.AddSingleton(docs);
            b.Services.AddBevel(o => o.ExportOnStart = false);
            b.Services.AddBevelSocialCards();
            await using var app = b.Build();
            app.MapSocialCards<Doc>("/cards/{*Path}", (List<Doc> d) => d, d => new SocialCardData { Title = d.Title });
            await app.StartAsync(ct);
            Assert.Equal("/cards/guide/intro.png", app.Services.GetRequiredService<SocialCardUrls>().ForItem(docs[0]));
            using var client = app.GetTestClient();
            using var res = await client.GetAsync("/cards/guide/intro.png", ct);
            Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void Catch_all_with_an_extension_suffix_fails_fast_at_map_time()
    {
        using var app = Build(_ => { });
#pragma warning disable ASP0017 // The invalid route is the point of this test.
        var ex = Assert.Throws<InvalidOperationException>(() =>
            app.MapSocialCards<Doc>("/cards/{*Path}.png", (List<Doc> d) => d, d => new SocialCardData { Title = d.Title }));
#pragma warning restore ASP0017
        Assert.Contains("catch-all", ex.Message);
    }
}
