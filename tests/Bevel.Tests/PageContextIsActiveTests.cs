using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Bevel.Tests;

public sealed class PageContextIsActiveTests
{
    private static BevelPageContext Make(string current, string pathBase = "", BevelOutputStyle style = BevelOutputStyle.DirectoryIndex,
        BevelTrailingSlash slash = BevelTrailingSlash.Default, string? siteUrl = null)
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddBevel(o =>
        {
            o.ExportOnStart = false;
            o.PathBase = pathBase;
            o.OutputStyle = style;
            o.TrailingSlash = slash;
            o.SiteUrl = siteUrl;
        });
        var app = builder.Build();
        var ctx = app.Services.CreateScope().ServiceProvider.GetRequiredService<BevelPageContext>();
        ctx.Set(current, null, null);
        return ctx;
    }

    [Theory]
    [InlineData("/guides/intro", "/guides/intro", false, true)]
    [InlineData("/guides/intro", "/guides/intro/", false, true)]
    [InlineData("/guides/intro", "/Guides/Intro", false, true)]
    [InlineData("/guides/intro", "/guides", false, false)]
    [InlineData("/guides/intro", "/guides", true, true)]
    [InlineData("/guides/intro/", "/guides/", true, true)]
    [InlineData("/guides-old/x", "/guides", true, false)]
    [InlineData("/guides", "/guides", true, true)]
    [InlineData("/guides/intro", "/guides/intro?x=1#top", false, true)]
    [InlineData("/guides/intro", "/guides#a", true, true)]
    [InlineData("/guides/intro", "/guides/intro/index.html", false, true)]
    [InlineData("/guides/intro", "/guides/intro.html", false, true)]
    [InlineData("/", "/", true, true)]
    [InlineData("/about", "/", true, false)]
    [InlineData("/about", "/index.html", true, false)]
    [InlineData("/about.html", "/about", false, true)]
    public void Matches(string current, string path, bool prefix, bool expected)
    {
        Assert.Equal(expected, Make(current).IsActive(path, prefix));
    }

    [Theory]
    [InlineData("/docs", "/docs/guides", true)]
    [InlineData("/docs", "/docs/guides/", true)]
    [InlineData("/docs", "/guides", true)]
    [InlineData("/docs", "/docsx/guides", false)]
    public void PathBase_IsStrippedFromTarget(string pathBase, string path, bool expected)
    {
        Assert.Equal(expected, Make("/guides", pathBase).IsActive(path));
    }

    [Fact]
    public void PathBase_RootTarget()
    {
        Assert.True(Make("/", "/docs").IsActive("/docs/", true));
        Assert.False(Make("/about", "/docs").IsActive("/docs", true));
    }

    [Theory]
    [InlineData(BevelOutputStyle.FlatHtml, BevelTrailingSlash.Default, "/guides/intro.html")]
    [InlineData(BevelOutputStyle.DirectoryIndex, BevelTrailingSlash.Always, "/guides/intro/")]
    [InlineData(BevelOutputStyle.DirectoryIndex, BevelTrailingSlash.Never, "/guides/intro")]
    [InlineData(BevelOutputStyle.DirectoryIndex, BevelTrailingSlash.Default, "/guides/intro")]
    public void ShapedLinks_Match(BevelOutputStyle style, BevelTrailingSlash slash, string link)
    {
        var ctx = Make("/guides/intro", "/docs", style, slash);
        Assert.True(ctx.IsActive("/docs" + link));
        Assert.True(ctx.IsActive(link));
        Assert.True(ctx.IsActive("/docs" + link, true));
    }

    [Fact]
    public void AbsoluteUrls_MatchOnlyOnSiteOrigin()
    {
        var ctx = Make("/guides/intro", siteUrl: "https://example.com");
        Assert.True(ctx.IsActive("https://example.com/guides/intro"));
        Assert.True(ctx.IsActive("https://example.com/guides?x=1", true));
        Assert.False(ctx.IsActive("https://other.com/guides/intro"));
        Assert.False(Make("/guides/intro").IsActive("https://example.com/guides/intro"));
    }
}
