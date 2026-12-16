using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace Bevel.Tests;

public sealed class OptionsBindingTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"bevel-optbind-{Guid.NewGuid():N}");

    public OptionsBindingTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "wwwroot"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    private sealed class SiteUrlProvider
    {
        public string Url => "https://di.test";
    }

    private static BevelOptions Resolve(Action<IServiceCollection> setup)
    {
        var services = new ServiceCollection();
        setup(services);
        using var sp = services.BuildServiceProvider();
        return sp.GetRequiredService<IOptions<BevelOptions>>().Value;
    }

    private static IConfiguration Config(Dictionary<string, string?> values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values).Build();

    [Fact]
    public void InMemoryConfig_BindsSection()
    {
        var o = Resolve(s =>
        {
            s.AddSingleton(Config(new()
            {
                ["Bevel:SiteUrl"] = "https://cfg.test", ["Bevel:PathBase"] = "/docs",
                ["Bevel:OutputStyle"] = "DirectoryIndex", ["Bevel:TrailingSlash"] = "Always"
            }));
            s.AddBevel();
        });
        Assert.Equal("https://cfg.test", o.SiteUrl);
        Assert.Equal("/docs", o.PathBase);
        Assert.Equal(BevelOutputStyle.DirectoryIndex, o.OutputStyle);
        Assert.Equal(BevelTrailingSlash.Always, o.TrailingSlash);
    }

    [Fact]
    public void EnvironmentVariable_Binds()
    {
        Environment.SetEnvironmentVariable("BEVEL__SITEURL", "https://env.test");
        try
        {
            var cfg = new ConfigurationBuilder().AddEnvironmentVariables().Build();
            var o = Resolve(s =>
            {
                s.AddSingleton<IConfiguration>(cfg);
                s.AddBevel();
            });
            Assert.Equal("https://env.test", o.SiteUrl);
        }
        finally
        {
            Environment.SetEnvironmentVariable("BEVEL__SITEURL", null);
        }
    }

    [Fact]
    public void CodeCallback_OverridesConfig()
    {
        var o = Resolve(s =>
        {
            s.AddSingleton(Config(new() { ["Bevel:SiteUrl"] = "https://cfg.test", ["Bevel:PathBase"] = "/cfg" }));
            s.AddBevel(x => x.SiteUrl = "https://code.test");
        });
        Assert.Equal("https://code.test", o.SiteUrl);
        Assert.Equal("/cfg", o.PathBase);
    }

    [Fact]
    public void BareServiceCollection_DoesNotThrow()
    {
        var o = Resolve(s => s.AddBevel());
        Assert.Null(o.SiteUrl);
    }

    [Fact]
    public void EmptySection_DoesNotThrow()
    {
        var o = Resolve(s =>
        {
            s.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
            s.AddBevel();
        });
        Assert.Null(o.SiteUrl);
    }

    [Fact]
    public void ServiceProviderOverload_ResolvesServices_AndOldLambdaStillCompiles()
    {
        var o = Resolve(s =>
        {
            s.AddSingleton<SiteUrlProvider>();
            s.AddSingleton(Config(new() { ["Bevel:SiteUrl"] = "https://cfg.test" }));
            s.AddBevel((x, sp) => x.SiteUrl = sp.GetRequiredService<SiteUrlProvider>().Url);
        });
        Assert.Equal("https://di.test", o.SiteUrl);
        Assert.Equal("https://old.test", Resolve(s => s.AddBevel(x => x.SiteUrl = "https://old.test")).SiteUrl);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ConfigureWithDependency_Works_LiveAndExport(bool live)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = _root });
        if (live) builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
            { ["Bevel:SiteUrl"] = "https://cfg.test" });
        builder.Services.AddSingleton<SiteUrlProvider>();
        builder.Services.AddBevel(o =>
        {
            o.ExportOnStart = false;
            o.IsDevelopment = true;
            o.OutputPath = Path.Combine(_root, "dist");
        });
        builder.Services.AddOptions<BevelOptions>().Configure<SiteUrlProvider>((o, p) => o.SiteUrl = p.Url);
        await using var app = builder.Build();
        app.MapStatic("/", () => BevelResults.Html("home"));
        app.MapSitemap();

        string xml;
        if (live)
        {
            await app.StartAsync(TestContext.Current.CancellationToken);
            xml = await app.GetTestClient().GetStringAsync("/sitemap.xml", TestContext.Current.CancellationToken);
            await app.StopAsync(TestContext.Current.CancellationToken);
        }
        else
        {
            await app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken);
            xml = await File.ReadAllTextAsync(Path.Combine(_root, "dist", "sitemap.xml"),
                TestContext.Current.CancellationToken);
        }

        Assert.Contains("<loc>https://di.test/</loc>", xml);
    }

    [Fact]
    public void NullConfigure_IsNotAmbiguous()
    {
        Assert.NotNull(new ServiceCollection().AddBevel(null));
        Assert.NotNull(WebApplication.CreateBuilder().AddBevel(null));
    }
}
