using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Primitives;
using Bevel.Tests.Components;
using Xunit;

namespace Bevel.Tests;

/// <summary>
///     <c>RouteEndpointDataSource.Endpoints</c> rebuilds every Minimal API endpoint on each read. Export, sitemap and
///     Production fallback paths must not read it in proportion to the number of links, pages or requests.
/// </summary>
public sealed class EndpointReadCostTests : IDisposable
{
    private const int Pages = 40;
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"bevel-reads-{Guid.NewGuid():N}");

    public EndpointReadCostTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "wwwroot"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    private (WebApplication App, CountingDataSource Counter) Build()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ContentRootPath = _root,
            WebRootPath = Path.Combine(_root, "wwwroot")
        });
        builder.Services.AddSingleton<TestArticleStore>();
        builder.Services.AddBevel(o => o.ExportOnStart = false);
        var app = builder.Build();
        var counter = new CountingDataSource();
        ((IEndpointRouteBuilder)app).DataSources.Add(counter);
        app.MapStatic<TestPostPage>("/posts/{Slug}", (TestArticleStore s) => s.Articles);
        for (var i = 0; i < Pages; i++) app.MapStatic<TestLinkerPage>($"/linker-{i}"); // each calls Links.To once
        app.MapStatic<TestHomePage>("/excluded").ExcludeFromStaticExport();
        return (app, counter);
    }

    [Fact]
    public async Task EveryMappedRegistration_HasTheCachingRegistry()
    {
        var (app, _) = Build();
        await using var host = app;
        var registry = app.Services.GetRequiredService<BevelEndpointRegistry>();
        Assert.All(registry.Registrations, r =>
        {
            Assert.Same(registry, r.Registry);
            Assert.NotNull(r.RootAccessor);
        });
    }

    [Fact]
    public async Task Export_ReadsEndpointDataSources_NotInProportionToLinksOrPages()
    {
        var (app, counter) = Build();
        await using var host = app;
        var result = await app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(result.Files.Count >= Pages);
        Assert.True(File.Exists(Path.Combine(_root, "wwwroot", "linker-0", "index.html")));
        // A fixed handful of reads (cached snapshot + framework), never one per link (>= 40) or per page.
        Assert.InRange(counter.Reads, 1, 8);
    }

    [Fact]
    public async Task RepeatedLookups_ReuseCachedEndpoints_AndLateMappingInvalidates()
    {
        var (app, counter) = Build();
        await using var host = app;
        var registry = app.Services.GetRequiredService<BevelEndpointRegistry>();
        var regs = registry.Registrations;

        foreach (var r in regs) _ = r.IsExcludedFromExport;
        var afterFirst = counter.Reads;
        for (var i = 0; i < 200; i++)
            foreach (var r in regs)
                _ = r.IsExcludedFromExport;
        Assert.Equal(afterFirst, counter.Reads);

        Assert.Contains(regs, r => r.IsExcludedFromExport);
        var late = app.MapStatic<TestHomePage>("/late").ExcludeFromStaticExport();
        Assert.NotNull(late);
        Assert.Equal(regs.Count(r => r.IsExcludedFromExport) + 1,
            registry.Registrations.Count(r => r.IsExcludedFromExport));

        var routes = await registry.GetRoutesAsync(app.Services, TestContext.Current.CancellationToken);
        Assert.Contains(routes, r => r.Path == "/late" && !r.IsExported);
    }

    private (WebApplication App, RouteGroupBuilder Group) BuildWithEarlyRead()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ContentRootPath = _root,
            WebRootPath = Path.Combine(_root, "wwwroot")
        });
        builder.Services.AddAuthorization();
        builder.Services.AddBevel(o => o.ExportOnStart = false);
        var app = builder.Build();
        app.MapStatic<TestHomePage>("/");
        var group = app.MapGroup("/secret");
        group.MapStatic<TestHomePage>("/area");
        foreach (var r in app.Services.GetRequiredService<BevelEndpointRegistry>().Registrations)
            Assert.False(r.IsExcludedFromExport); // early read fills the endpoint cache
        return (app, group);
    }

    // ASP.NET Core rejects conventions added to an endpoint builder after its endpoints were built, but a route
    // group's own conventions can still be added later and apply on the next read.
    [Fact]
    public async Task LateGroupRequireAuthorization_AfterEarlyRead_StillFailsClosedOnExport()
    {
        var (app, group) = BuildWithEarlyRead();
        await using var host = app;
        group.RequireAuthorization();
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Contains("/secret/area", ex.Message);
        Assert.False(File.Exists(Path.Combine(_root, "wwwroot", "secret", "area", "index.html")));
    }

    [Fact]
    public async Task LateGroupExcludeFromStaticExport_AfterEarlyRead_IsNotExported()
    {
        var (app, group) = BuildWithEarlyRead();
        await using var host = app;
        group.ExcludeFromStaticExport();
        var result = await app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken);
        Assert.DoesNotContain(result.Files, f => f.Route == "/secret/area");
        Assert.Contains(result.Files, f => f.Route == "/");
        Assert.False(File.Exists(Path.Combine(_root, "wwwroot", "secret", "area", "index.html")));
    }

    private sealed class CountingDataSource : EndpointDataSource
    {
        private int _reads;
        public int Reads => Volatile.Read(ref _reads);

        public override IReadOnlyList<Endpoint> Endpoints
        {
            get
            {
                Interlocked.Increment(ref _reads);
                return [];
            }
        }

        public override IChangeToken GetChangeToken() => new CancellationChangeToken(CancellationToken.None);
    }
}
