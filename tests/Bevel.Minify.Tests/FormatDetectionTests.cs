using Bevel.Minify.Internal;
using Bevel.Minify.Tests.TestSite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Bevel.Minify.Tests;

public sealed class FormatDetectionTests : SiteTestBase
{
    [Theory]
    [InlineData("site.css", BevelMinifyFormat.Css, "text/css; charset=utf-8")]
    [InlineData("a/b/site.CSS", BevelMinifyFormat.Css, "text/css; charset=utf-8")]
    [InlineData("app.js", BevelMinifyFormat.JavaScript, "text/javascript; charset=utf-8")]
    [InlineData("app.Mjs", BevelMinifyFormat.JavaScript, "text/javascript; charset=utf-8")]
    [InlineData("APP.MJS", BevelMinifyFormat.JavaScript, "text/javascript; charset=utf-8")]
    [InlineData("index.html", BevelMinifyFormat.Html, "text/html; charset=utf-8")]
    [InlineData("old.HTM", BevelMinifyFormat.Html, "text/html; charset=utf-8")]
    [InlineData("x/Page.Html", BevelMinifyFormat.Html, "text/html; charset=utf-8")]
    public void TryDetect_ByExtension(string path, BevelMinifyFormat expected, string contentType)
    {
        Assert.True(MinifyFormats.TryDetect(path, out var format, out var ct));
        Assert.Equal(expected, format);
        Assert.Equal(contentType, ct);
    }

    [Theory]
    [InlineData("notes.txt")]
    [InlineData("data.json")]
    [InlineData("noextension")]
    [InlineData("image.png")]
    public void TryDetect_UnknownExtension_ReturnsFalse(string path)
    {
        Assert.False(MinifyFormats.TryDetect(path, out _, out var ct));
        Assert.Equal(string.Empty, ct);
    }

    [Theory]
    [InlineData("text/html; charset=utf-8", BevelMinifyFormat.Html)]
    [InlineData("TEXT/HTML", BevelMinifyFormat.Html)]
    [InlineData("text/css", BevelMinifyFormat.Css)]
    [InlineData("text/css; charset=utf-8", BevelMinifyFormat.Css)]
    [InlineData("text/javascript", BevelMinifyFormat.JavaScript)]
    [InlineData("application/javascript", BevelMinifyFormat.JavaScript)]
    [InlineData("application/javascript; charset=utf-8", BevelMinifyFormat.JavaScript)]
    public void TryFromContentType_Supported(string contentType, BevelMinifyFormat expected)
    {
        Assert.True(MinifyFormats.TryFromContentType(contentType, out var format));
        Assert.Equal(expected, format);
    }

    [Theory]
    [InlineData("application/json")]
    [InlineData("application/json; charset=utf-8")]
    [InlineData("text/plain")]
    [InlineData("image/svg+xml")]
    [InlineData("")]
    public void TryFromContentType_Unsupported(string contentType) =>
        Assert.False(MinifyFormats.TryFromContentType(contentType, out _));

    [Fact]
    public void Defaults_AreSensible()
    {
        var o = new BevelMinifyOptions();
        Assert.True(o.Html && o.Css && o.JavaScript && o.MinifyAssetsOnExport);
        Assert.False(o.MinifyInDevelopment);
        Assert.Equal(BevelMinifyErrorPolicy.Warn, o.OnError);
        Assert.Equal(10 * 1024 * 1024, o.MaxInputBytes);
        Assert.Equal(["**/*.min.css", "**/*.min.js", "**/*.min.mjs"], o.Exclude);
    }

    [Fact]
    public async Task ValidOptions_StartCleanly()
    {
        var app = Build(minify: o => o.Exclude.Add("vendor/**"));
        await app.StartAsync(Ct);
    }

    [Theory]
    [InlineData("/abs.css")]
    [InlineData("../up.css")]
    [InlineData("a/../../up.css")]
    [InlineData("")]
    [InlineData("   ")]
    public async Task InvalidExcludeGlob_FailsOnStart(string glob)
    {
        var app = Build(minify: o => o.Exclude.Add(glob));
        var ex = await Assert.ThrowsAsync<OptionsValidationException>(() => app.StartAsync(Ct));
        Assert.Contains("Exclude", ex.Message);
    }

    [Fact]
    public async Task InvalidOnError_FailsOnStart()
    {
        var app = Build(minify: o => o.OnError = (BevelMinifyErrorPolicy)99);
        var ex = await Assert.ThrowsAsync<OptionsValidationException>(() => app.StartAsync(Ct));
        Assert.Contains("OnError", ex.Message);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task NonPositiveMaxInputBytes_FailsOnStart(long value)
    {
        var app = Build(minify: o => o.MaxInputBytes = value);
        var ex = await Assert.ThrowsAsync<OptionsValidationException>(() => app.StartAsync(Ct));
        Assert.Contains("MaxInputBytes", ex.Message);
    }

    [Fact]
    public void AddBevelMinify_Twice_RegistersOneOfEachTransform()
    {
        var services = new ServiceCollection();
        services.AddBevelMinify();
        services.AddBevelMinify(o => o.Html = false);

        Assert.Single(services, d => d.ServiceType == typeof(IBevelOutputTransform));
        Assert.Single(services, d => d.ServiceType == typeof(IBevelAssetTransform));
        Assert.Single(services, d => d.ServiceType == typeof(IBevelMinifier));
        Assert.Single(services, d => d.ServiceType == typeof(IValidateOptions<BevelMinifyOptions>));
    }

    [Fact]
    public void AddBevelMinify_Twice_ResolvesSingleTransformInstances_AndAppliesBothConfigures()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<Microsoft.Extensions.Hosting.IHostEnvironment>(
            new Microsoft.Extensions.Hosting.Internal.HostingEnvironment());
        services.AddBevelMinify(o => o.Html = false);
        services.AddBevelMinify(o => o.Css = false);
        using var sp = services.BuildServiceProvider();

        Assert.Single(sp.GetServices<IBevelOutputTransform>());
        Assert.Single(sp.GetServices<IBevelAssetTransform>());
        var opts = sp.GetRequiredService<IOptions<BevelMinifyOptions>>().Value;
        Assert.False(opts.Html);
        Assert.False(opts.Css);
    }
}
