using System.Runtime.CompilerServices;
using Bevel.Feeds.Internal;
using Microsoft.AspNetCore.Components;

namespace Bevel.Feeds.Tests;

/// <summary>Minimal <see cref="ISiteLinks" />: path base on assets, site URL on absolute links.</summary>
internal sealed class FakeLinks(string pathBase = "", string siteUrl = "https://example.com") : ISiteLinks
{
    public string To(object item) => throw new NotSupportedException();
    public string To<TPage>(object itemOrRouteValues) where TPage : IComponent => throw new NotSupportedException();
    public string To<TPage>() where TPage : IComponent => throw new NotSupportedException();

    public string Asset(string path) =>
        path.StartsWith('/') && !path.StartsWith("//", StringComparison.Ordinal) ? pathBase + path : path;

    public string AbsoluteUrl(string url) =>
        url.StartsWith('/') ? siteUrl + url : url;
}

internal static class Samples
{
    public static BevelOptions Options(string siteUrl = "https://example.com", string pathBase = "") =>
        new() { SiteUrl = siteUrl, PathBase = pathBase };

    public static BevelFeed Feed() => new("My Blog", new[]
    {
        new BevelFeedItem("/posts/b", "Second & <best>")
        {
            Summary = "Plain summary",
            ContentHtml = "<p>a & b</p><script>x</script>",
            Published = new DateTimeOffset(2024, 3, 5, 10, 30, 15, TimeSpan.FromHours(5)),
            Updated = new DateTimeOffset(2024, 3, 6, 8, 0, 0, TimeSpan.Zero),
            Authors = [new BevelFeedAuthor("Ann") { Email = "ann@example.com", Url = "/about" }],
            Categories = ["dotnet", "web"],
            ImageUrl = "/img/b.png",
            Enclosure = new BevelFeedEnclosure("/files/b.mp3", "audio/mpeg", 1234)
        },
        new BevelFeedItem("https://other.example/a", "First")
        {
            Id = "tag:example.com,2024:a",
            Summary = "Only summary",
            Published = new DateTimeOffset(2024, 1, 2, 3, 4, 5, TimeSpan.Zero)
        }
    })
    {
        Description = "All about things",
        Language = "en-US",
        ImageUrl = "/logo.png",
        Authors = [new BevelFeedAuthor("Site Owner") { Email = "owner@example.com" }]
    };

    public static ResolvedFeed Resolve(BevelFeed? feed = null, string route = "/feed", string pathBase = "/repo") =>
        FeedNormalizer.Normalize(feed ?? Feed(), route, new FakeLinks(pathBase), Options(pathBase: pathBase));
}

internal static class Golden
{
    public static void Assert(string name, string actual, [CallerFilePath] string? caller = null)
    {
        var source = Path.Combine(Path.GetDirectoryName(caller)!, "Golden", name);
        if (Environment.GetEnvironmentVariable("BEVEL_UPDATE_GOLDEN") == "1")
        {
            File.WriteAllText(source, actual, new System.Text.UTF8Encoding(false));
            return;
        }

        var expected = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Golden", name));
        Xunit.Assert.Equal(expected, actual);
    }
}
