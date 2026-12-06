using Bevel.Images.Internal;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Bevel.Images.Tests;

/// <summary>The effective PathBase (configured, or the request's) is stripped once from an already-prefixed src.</summary>
public sealed class PathBaseResolutionTests : ImagesScopeTestBase
{
    [Fact]
    public async Task A_request_PathBase_is_stripped_from_an_already_prefixed_src()
    {
        using var root = Build();
        using var scope = root.CreateScope();
        root.GetRequiredService<IHttpContextAccessor>().HttpContext =
            new DefaultHttpContext { RequestServices = scope.ServiceProvider, Request = { PathBase = "/sub2" } };
        try
        {
            var r = await Prep(scope).PrepareAsync(new PrepareRequest("/sub2/pics/baseline.jpg"), Ct);
            Assert.NotEmpty(r.Variants);
            Assert.DoesNotContain(_log, static m => m.Contains("BEVEL131", StringComparison.Ordinal));
        }
        finally { root.GetRequiredService<IHttpContextAccessor>().HttpContext = null; }
    }

    [Fact]
    public async Task A_configured_PathBase_is_stripped_once_in_an_export_scope()
    {
        using var root = Build("/repo");
        using var scope = root.CreateScope();
        var run = new object();
        scope.ServiceProvider.GetRequiredService<BevelExportState>()
            .Activate(new Dictionary<BevelEndpointRegistration, HashSet<string>>(), run: run);
        var r = await Prep(scope).PrepareAsync(new PrepareRequest("/repo/pics/baseline.jpg"), Ct);
        Assert.NotEmpty(r.Variants);
        Assert.All(root.GetRequiredService<ImageRequirementCollector>().Snapshot(run), e => Assert.StartsWith("pics/", e.Key));
    }

    [Fact]
    public async Task A_real_folder_named_like_the_base_is_used_only_when_the_stripped_path_is_not_served()
    {
        using var root = Build("/sub");
        using var scope = root.CreateScope();
        // wwwroot/sub/pics/only-in-sub.jpg exists, wwwroot/pics/only-in-sub.jpg does not: the literal path is used.
        var literal = await Prep(scope).PrepareAsync(new PrepareRequest("/sub/pics/only-in-sub.jpg"), Ct);
        Assert.NotEmpty(literal.Variants);
        Assert.Contains("/sub/pics/only-in-sub.jpg", literal.FallbackSrc);
        // Both could match: the stripped one wins, and it is stripped only once (/sub/sub/... is not turned into /...).
        var stripped = await Prep(scope).PrepareAsync(new PrepareRequest("/sub/pics/baseline.jpg"), Ct);
        Assert.Equal("/pics/baseline.jpg", stripped.FallbackSrc);
        var twice = await Prep(scope).PrepareAsync(new PrepareRequest("/sub/sub/pics/baseline.jpg"), Ct);
        Assert.Empty(twice.Variants);
    }

    [Fact]
    public async Task With_the_real_SiteLinks_a_request_PathBase_prefixes_src_and_srcset_exactly_once()
    {
        var s = new ServiceCollection();
        s.AddLogging();
        s.Configure<BevelOptions>(o => o.ExportOnStart = false);
        s.AddSingleton<Microsoft.AspNetCore.Hosting.IWebHostEnvironment>(new Env(_root, _web));
        s.AddBevel();
        s.AddBevelImages();
        await using var root = s.BuildServiceProvider();
        await using var scope = root.CreateAsyncScope();
        root.GetRequiredService<IHttpContextAccessor>().HttpContext =
            new DefaultHttpContext { RequestServices = scope.ServiceProvider, Request = { PathBase = "/sub2" } };
        try
        {
            var images = scope.ServiceProvider.GetRequiredService<IBevelImages>();
            foreach (var src in new[] { "/pics/baseline.jpg", "/sub2/pics/baseline.jpg" })
            {
                var r = await images.PrepareAsync(new BevelImageRequest(src), Ct);
                Assert.Equal("/sub2/pics/baseline.jpg", r.Src);
                Assert.StartsWith("/sub2/pics/baseline.480w.", r.SrcSet);
                Assert.DoesNotContain("/sub2/sub2", r.SrcSet);
                Assert.All(r.Variants, v => Assert.StartsWith("/sub2/pics/", v.Url));
            }
        }
        finally { root.GetRequiredService<IHttpContextAccessor>().HttpContext = null; }
    }
}
