using System.Collections;
using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Strop.Tests.Components;
using Xunit;

namespace Strop.Tests;

public sealed class NoModelParamPage : ComponentBase
{
    [Parameter] public string Slug { get; set; } = "";
}

public sealed class TwoModelParamsPage : ComponentBase
{
    [Parameter] public TestBlogArticle First { get; set; } = default!;
    [Parameter] public TestBlogArticle Second { get; set; } = default!;
}

public sealed class MarkedModelPage : ComponentBase
{
    [Parameter] public TestBlogArticle First { get; set; } = default!;
    [Parameter] [StropModel] public TestBlogArticle Second { get; set; } = default!;
}

public sealed class ModelMappingTests : IDisposable
{
    private static readonly TestArticleStore Store = new();
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"strop-model-{Guid.NewGuid():N}");

    public ModelMappingTests()
    {
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    private WebApplication Build(bool testServer = false)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = _root });
        builder.Host.UseDefaultServiceProvider(o =>
        {
            o.ValidateScopes = true;
            o.ValidateOnBuild = true;
        });
        if (testServer) builder.WebHost.UseTestServer();
        builder.Services.AddSingleton<TestArticleStore>();
        builder.Services.AddScoped<ScopedStore>();
        builder.Services.AddStrop(o =>
        {
            o.ExportOnStart = false;
            o.IsDevelopment = true;
        });
        return builder.Build();
    }

    private static async Task<IReadOnlyList<string>> Routes(WebApplication app)
    {
        return await app.Services.GetRequiredService<StropEndpointRegistry>()
            .GetAllRoutesAsync(app.Services, TestContext.Current.CancellationToken);
    }

    // ---- item sources ----------------------------------------------------------------------

    [Fact]
    public async Task ModelType_FromDelegateReturnType_AndPageParameter()
    {
        await using var app = Build();
        app.MapStatic<TestPostPage>("/posts/{Slug}", (TestArticleStore s) => s.Articles);
        Assert.Equal(["/posts/first", "/posts/second", "/posts/third"], await Routes(app));
        Assert.Equal(typeof(TestBlogArticle),
            app.Services.GetRequiredService<StropEndpointRegistry>().Registrations[0].ItemType);
    }

    public static IEnumerable<object[]> Sources()
    {
        return
        [
            [(Delegate)((TestArticleStore s) => s.Articles.ToArray())],
            [(Delegate)((TestArticleStore s) => s.Articles.ToList())],
            [(Delegate)((TestArticleStore s) => Task.FromResult(s.Articles))],
            [
                (Delegate)(async (TestArticleStore s, CancellationToken ct) =>
                {
                    await Task.Yield();
                    return s.Articles.AsEnumerable();
                })
            ],
            [(Delegate)((TestArticleStore s) => ValueTask.FromResult<IReadOnlyList<TestBlogArticle>>(s.Articles))],
            [(Delegate)((TestArticleStore s) => AsyncItems(s))],
            [(Delegate)((TestArticleStore s) => Task.FromResult(AsyncItems(s)))]
        ];
    }

    private static async IAsyncEnumerable<TestBlogArticle> AsyncItems(TestArticleStore s)
    {
        foreach (var a in s.Articles)
        {
            await Task.Yield();
            yield return a;
        }
    }

    [Theory]
    [MemberData(nameof(Sources))]
    public async Task SupportedReturnTypes_Work_ForExportAndLiveRequests(Delegate items)
    {
        await using var app = Build(true);
        app.MapStatic<TestPostPage>("/posts/{Slug}", items);
        Assert.Equal(["/posts/first", "/posts/second", "/posts/third"], await Routes(app));

        await app.StartAsync(TestContext.Current.CancellationToken);
        var html = await app.GetTestClient().GetStringAsync("/posts/second", TestContext.Current.CancellationToken);
        Assert.Contains("Second Article", html);
        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task ScopedService_InDelegate_Works_ForExportAndLive_UnderValidateScopes()
    {
        await using var app = Build(true);
        app.MapStatic<TestPostPage>("/posts/{Slug}", (ScopedStore s) => s.Articles);
        await using var scope = app.Services.CreateAsyncScope();
        var routes = await app.Services.GetRequiredService<StropEndpointRegistry>()
            .GetAllRoutesAsync(scope.ServiceProvider, TestContext.Current.CancellationToken);
        Assert.Equal(3, routes.Count);
        await app.StartAsync(TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK,
            (await app.GetTestClient().GetAsync("/posts/third", TestContext.Current.CancellationToken)).StatusCode);
        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task ScopedService_Live_ResolvesFromRequestScope()
    {
        await using var app = Build(true);
        app.MapStatic<TestPostPage>("/posts/{Slug}", (ScopedStore s) => s.Articles);
        await app.StartAsync(TestContext.Current.CancellationToken);
        var resp = await app.GetTestClient().GetAsync("/posts/first", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    // ---- map-time errors -------------------------------------------------------------------

    private static InvalidOperationException MapError(Action map)
    {
        return Assert.Throws<InvalidOperationException>(map);
    }

    [Fact]
    public async Task ReturnsString_Throws()
    {
        await using var app = Build();
        var ex = MapError(() => app.MapStatic<TestPostPage>("/posts/{Slug}", () => "nope"));
        Assert.Contains("returns string", ex.Message);
        Assert.Contains("IEnumerable<T>", ex.Message);
    }

    [Fact]
    public async Task ReturnsIResult_Throws()
    {
        await using var app = Build();
        var ex = MapError(() => app.MapStatic<TestPostPage>("/posts/{Slug}", () => Results.Ok()));
        Assert.Contains("IResult", ex.Message);
        Assert.Contains("MapStatic(pattern, handler)", ex.Message);
    }

    [Fact]
    public async Task ReturnsNonGenericEnumerable_Throws()
    {
        await using var app = Build();
        var ex = MapError(() => app.MapStatic<TestPostPage>("/posts/{Slug}", () => new ArrayList()));
        Assert.Contains("non-generic ArrayList", ex.Message);
        var ex2 = MapError(() => app.MapStatic<TestPostPage>("/posts/{Slug}", () => (IEnumerable)new object[0]));
        Assert.Contains("non-generic IEnumerable", ex2.Message);
    }

    [Fact]
    public async Task ReturnsNonCollection_AndVoidTask_Throw()
    {
        await using var app = Build();
        Assert.Contains("not a collection",
            MapError(() => app.MapStatic<TestPostPage>("/posts/{Slug}", () => 42)).Message);
        Assert.Contains("not a collection",
            MapError(() => app.MapStatic<TestPostPage>("/posts/{Slug}", () => Task.CompletedTask)).Message);
        Assert.Contains("not a collection",
            MapError(() => app.MapStatic<TestPostPage>("/posts/{Slug}", () => { })).Message);
    }

    [Fact]
    public async Task ItemType_NotAssignableToPageParameter_NamesBothTypesPageAndParameter()
    {
        await using var app = Build();
        var ex = MapError(() => app.MapStatic<TestPostPage>("/x/{Slug}", () => new[] { new OrphanItem("a") }));
        Assert.Contains("OrphanItem", ex.Message);
        Assert.Contains("TestPostPage", ex.Message);
        Assert.Contains("Post (TestBlogArticle)", ex.Message);
        Assert.Contains("[Parameter] public OrphanItem", ex.Message);
    }

    [Fact]
    public async Task StropModelParameter_NotAssignable_NamesParameter()
    {
        await using var app = Build();
        var ex = MapError(() => app.MapStatic<MarkedModelPage>("/x/{Slug}", () => new[] { new OrphanItem("a") }));
        Assert.Contains("[StropModel] parameter MarkedModelPage.Second", ex.Message);
        Assert.Contains("OrphanItem", ex.Message);
    }

    [Fact]
    public async Task Page_WithoutModelParameter_Throws()
    {
        await using var app = Build();
        var ex = MapError(() => app.MapStatic<NoModelParamPage>("/posts/{Slug}", (TestArticleStore s) => s.Articles));
        Assert.Contains("NoModelParamPage", ex.Message);
        Assert.Contains("Slug (String)", ex.Message);
        Assert.Contains("[Parameter] public TestBlogArticle", ex.Message);
    }

    [Fact]
    public async Task Page_WithManyModelParameters_Throws_AndStropModelDisambiguates()
    {
        await using var app = Build();
        var ex = MapError(() => app.MapStatic<TwoModelParamsPage>("/posts/{Slug}", (TestArticleStore s) => s.Articles));
        Assert.Contains("[StropModel]", ex.Message);
        Assert.Contains("First, Second", ex.Message);

        app.MapStatic<MarkedModelPage>("/marked/{Slug}", (TestArticleStore s) => s.Articles);
        var bound = StropConventionBinder.BindParameters(typeof(MarkedModelPage), Store.Articles[0]);
        Assert.Equal(Store.Articles[0], bound["Second"]);
        Assert.False(bound.ContainsKey("First"));
    }

    [Fact]
    public async Task BadRouteToken_Throws_ListingProperties()
    {
        await using var app = Build();
        var ex = MapError(() => app.MapStatic<TestPostPage>("/posts/{Nope}", (TestArticleStore s) => s.Articles));
        Assert.Contains("'{Nope}'", ex.Message);
        Assert.Contains("TestBlogArticle", ex.Message);
        Assert.Contains("Available properties: Slug, Title, Body", ex.Message);
    }

    [Fact]
    public async Task SingleMapping_WithTokens_Throws()
    {
        await using var app = Build();
        var ex = MapError(() => app.MapStatic<TestHomePage>("/x/{Slug}"));
        Assert.Contains("{Slug}", ex.Message);
        Assert.Contains("items delegate", ex.Message);
    }

    [Fact]
    public async Task Paged_FollowsSameRules()
    {
        await using var app = Build();
        Assert.Contains("not a collection",
            MapError(() => app.MapStaticPaged<TestPagedPage>("/p/{PageNumber}", () => 1)).Message);
        var ex = MapError(() =>
            app.MapStaticPaged<TestPostPage>("/p/{PageNumber}", (TestArticleStore s) => s.Articles));
        Assert.Contains("StropPagedResult<TestBlogArticle>", ex.Message);
        var tok = MapError(() => app.MapStaticPaged<TestPagedPage>("/p/{Nope}", (TestArticleStore s) => s.Articles));
        Assert.Contains("PageNumber", tok.Message);

        app.MapStaticPaged<TestPagedPage>("/p/{PageNumber}", async (TestArticleStore s) =>
        {
            await Task.Yield();
            return s.Articles;
        }, 2);
        Assert.Equal(["/p/1", "/p/2"], await Routes(app));
    }

    // ---- links -----------------------------------------------------------------------------

    [Fact]
    public async Task Links_KeyedByModel_AmbiguityAndExplicitPage()
    {
        await using var app = Build();
        app.MapStatic<TestPostPage>("/posts/{Slug}", (TestArticleStore s) => s.Articles);
        using var scope = app.Services.CreateScope();
        var links = scope.ServiceProvider.GetRequiredService<ISiteLinks>();
        Assert.Equal("/posts/first", links.To(Store.Articles[0]));

        app.MapStatic<MarkedModelPage>("/marked/{Slug}", (TestArticleStore s) => s.Articles);
        var ex = Assert.Throws<InvalidOperationException>(() => links.To(Store.Articles[0]));
        Assert.Contains("Links.To<TPage>(item)", ex.Message);
        Assert.Equal("/marked/first", links.To<MarkedModelPage>(Store.Articles[0]));
        Assert.Equal("/posts/first", links.To<TestPostPage>(Store.Articles[0]));
    }

    private sealed class ScopedStore
    {
        public IReadOnlyList<TestBlogArticle> Articles { get; } = Store.Articles;
    }
}
