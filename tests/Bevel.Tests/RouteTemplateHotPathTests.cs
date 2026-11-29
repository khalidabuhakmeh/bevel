using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Bevel.Tests.Components;
using Xunit;

namespace Bevel.Tests;

public sealed class RouteTemplateHotPathTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"bevel-hot-{Guid.NewGuid():N}");

    public RouteTemplateHotPathTests()
    {
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    private static string Reference(string value)
    {
        var parts = value.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return string.Join('/', parts.Select(Uri.EscapeDataString));
    }

    [Fact]
    public void EncodeSegment_MatchesEscapeDataString_OnFuzzedInputs()
    {
        var alphabet = "abcXYZ019-._~ /\\?#%&=+:@!$'()*,;\"<>[]{}|^`\u00e9\u00fc\u4e2d\u6587\ud83d\ude00\t\n";
        var rng = new Random(12345);
        // Edge cases first.
        var inputs = new List<string> { "", "/", "//", "a", "a/", "/a", "a//b", "a/b/c", " ", "a b/c d", "%2F", "a%b" };
        for (var i = 0; i < 20000; i++)
        {
            var len = rng.Next(0, 24);
            var chars = new char[len];
            for (var k = 0; k < len; k++) chars[k] = alphabet[rng.Next(alphabet.Length)];
            inputs.Add(new string(chars));
        }

        foreach (var input in inputs)
        {
            string expected;
            try
            {
                expected = Reference(input);
            }
            catch (UriFormatException)
            {
                Assert.Throws<UriFormatException>(() => BevelRouteTemplate.EncodeSegment(input));
                continue;
            }

            Assert.Equal(expected, BevelRouteTemplate.EncodeSegment(input));
        }
    }

    [Fact]
    public void Bind_AndMissingTokens_BehaveLikeBefore()
    {
        var t = new BevelRouteTemplate("/posts/{Slug}/{Author.Handle}");
        var item = new { Slug = "a b", Author = new { Handle = "x/y" } };
        Assert.Equal("/posts/a%20b/x/y", t.Bind(item));
        Assert.Empty(t.GetMissingTokens(item));
        Assert.False(t.HasMissingTokens(item));
        var partial = new { Slug = "s" };
        Assert.Equal(["Author.Handle"], t.GetMissingTokens(partial));
        Assert.True(t.HasMissingTokens(partial));
        Assert.Equal(["Slug", "Author.Handle"], t.GetMissingTokens(null));
        Assert.Equal("/posts/42", new BevelRouteTemplate("/posts/{Id}").Bind(42));
    }

    [Fact]
    public void ConcurrentBinding_Is_ThreadSafe()
    {
        var t = new BevelRouteTemplate("/posts/{Slug}");
        var items = Enumerable.Range(0, 64).Select(i => new TestBlogArticle($"s{i}", "t", "b")).ToArray();
        Parallel.For(0, 20000, new ParallelOptions { MaxDegreeOfParallelism = 16 }, i =>
        {
            var item = items[i % items.Length];
            Assert.Equal($"/posts/{item.Slug}", t.Bind(item));
        });
    }

    private (WebApplication App, IServiceScope Scope) Build(Action<WebApplication> map)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = _root });
        builder.Services.AddSingleton<TestArticleStore>();
        builder.Services.AddBevel(o => o.IsDevelopment = true);
        var app = builder.Build();
        map(app);
        return (app, app.Services.CreateScope());
    }

    [Fact]
    public async Task LinkCache_IsInvalidatedByALaterMapping_AndErrorsKeepTheirMessages()
    {
        var (app, scope) = Build(a => a.MapStatic<TestPostPage>("/posts/{Slug}", (TestArticleStore s) => s.Articles));
        await using var _ = app;
        using var __ = scope;
        var links = scope.ServiceProvider.GetRequiredService<ISiteLinks>();
        var item = new TestArticleStore().Articles[0];
        Assert.Equal("/posts/first", links.To(item));
        Assert.Equal("/posts/first", links.To(item)); // cached

        // A second mapping for the same type makes the link ambiguous: the cache must not hide that.
        app.MapStatic<TestOtherPage>("/other/{Slug}", (TestArticleStore s) => s.Articles);
        var ex = Assert.Throws<InvalidOperationException>(() => links.To(item));
        Assert.Contains("found 2 mappings", ex.Message);

        var orphan = Assert.Throws<InvalidOperationException>(() => links.To(new OrphanItem("x")));
        Assert.Contains("no MapStatic mapping renders that type", orphan.Message);
        Assert.Throws<InvalidOperationException>(() =>
            links.To(new OrphanItem("x"))); // still an error on the second call
    }

    [Fact]
    public async Task UnknownRouteValue_ListsKnownRoutes_InOrdinalOrder()
    {
        var (app, scope) = Build(a => a.MapStatic<TestPostPage>("/posts/{Slug}", (TestArticleStore s) => s.Articles));
        await using var _ = app;
        using var __ = scope;
        var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var i in new[] { 17, 3, 9, 25, 1, 22, 8, 14, 30, 5, 11 }) known.Add($"/posts/p{i:D2}");
        var registry = app.Services.GetRequiredService<BevelEndpointRegistry>();
        scope.ServiceProvider.GetRequiredService<BevelExportState>()
            .Activate(new Dictionary<BevelEndpointRegistration, HashSet<string>>
                { [registry.Registrations[0]] = known });
        var links = scope.ServiceProvider.GetRequiredService<ISiteLinks>();
        var ex = Assert.Throws<InvalidOperationException>(() => links.To<TestPostPage>(new { Slug = "nope" }));
        Assert.Contains(
            "known: /posts/p01, /posts/p03, /posts/p05, /posts/p08, /posts/p09, /posts/p11, /posts/p14, /posts/p17, … (11 total)",
            ex.Message);
    }
}
