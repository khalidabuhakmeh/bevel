using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Routing;
using Xunit;

namespace Bevel.Tests;

public sealed class RoutingAndConventionTests
{
    [Fact]
    public void RouteTemplate_BindsPropertiesNestedPathsAndFormats()
    {
        var template = new BevelRouteTemplate("/archive/{PublishedOn:yyyy}/{Author.Handle}/{Slug}");
        var post = new SamplePost("hello-world", "Hello World", new DateOnly(2026, 11, 20), new AuthorInfo("khalid"));

        var bound = template.Bind(post);
        Assert.Equal("/archive/2026/khalid/hello-world", bound);
        Assert.Equal("/archive/{PublishedOn}/{Author_Handle}/{Slug}", template.LiveRoutePattern);

        var rv = new RouteValueDictionary
        {
            ["PublishedOn"] = "2026",
            ["Author_Handle"] = "khalid",
            ["Slug"] = "hello-world"
        };
        Assert.True(template.Matches(post, rv));

        rv["Slug"] = "other";
        Assert.False(template.Matches(post, rv));
    }

    [Fact]
    public void RouteTemplate_BindsPrimitiveDirectly()
    {
        var template = new BevelRouteTemplate("/tags/{Tag}");
        Assert.Equal("/tags/dotnet", template.Bind("dotnet"));
        Assert.Equal("/tags/c%23", template.Bind("c#"));
    }

    [Fact]
    public void ConventionBinder_BindsItemByTypeAndMatchingProperties()
    {
        var post = new SamplePost("my-slug", "My Title", new DateOnly(2026, 1, 1), new AuthorInfo("ada"));

        var bound = BevelConventionBinder.BindParameters(
            typeof(SamplePostComponent),
            post,
            new { Title = "Override Title" });

        Assert.Same(post, bound["Post"]);
        Assert.Equal("my-slug", bound["Slug"]);
        Assert.Equal("Override Title", bound["Title"]);
    }

    [Theory]
    [InlineData("/", BevelOutputStyle.DirectoryIndex, "index.html")]
    [InlineData("/about", BevelOutputStyle.DirectoryIndex, "about/index.html")]
    [InlineData("/posts/hello-world/", BevelOutputStyle.DirectoryIndex, "posts/hello-world/index.html")]
    [InlineData("/rss.xml", BevelOutputStyle.DirectoryIndex, "rss.xml")]
    [InlineData("/404.html", BevelOutputStyle.DirectoryIndex, "404.html")]
    [InlineData("/", BevelOutputStyle.FlatHtml, "index.html")]
    [InlineData("/about", BevelOutputStyle.FlatHtml, "about.html")]
    [InlineData("/posts/hello-world", BevelOutputStyle.FlatHtml, "posts/hello-world.html")]
    public void OutputPathResolver_ResolvesExpectedPaths(string route, BevelOutputStyle style, string expected)
    {
        Assert.Equal(expected, BevelOutputPathResolver.ResolveRelativeFilePath(route, style));
    }

    private sealed record SamplePost(string Slug, string Title, DateOnly PublishedOn, AuthorInfo Author);

    private sealed record AuthorInfo(string Handle);

    private sealed class SamplePostComponent : ComponentBase
    {
        [Parameter] public SamplePost? Post { get; set; }
        [Parameter] public string? Title { get; set; }
        [Parameter] public string? Slug { get; set; }
    }
}
