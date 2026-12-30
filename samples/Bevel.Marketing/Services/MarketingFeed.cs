using Bevel.Marketing.Data;
using Microsoft.Extensions.DependencyInjection;

namespace Bevel.Marketing.Services;

/// <summary>Shared BevelFeed mapped to RSS 2.0, Atom 1.0, and JSON Feed 1.1 for release notes.</summary>
public static class MarketingFeed
{
    public static BevelFeed Build(IServiceProvider services)
    {
        var data = services.GetRequiredService<ISiteData>();
        var links = services.GetRequiredService<ISiteLinks>();

        var items = data.Changelog.Select(entry => new BevelFeedItem(links.To(entry), entry.FullTitle)
        {
            Summary = entry.Summary,
            Published = new DateTimeOffset(entry.ReleaseDate.ToDateTime(new TimeOnly(14, 0), DateTimeKind.Utc)),
            Authors = [new BevelFeedAuthor(data.Product.Name) { Email = data.Product.ContactEmail }],
            Categories = [entry.Area]
        });

        return new BevelFeed($"{data.Product.Name} — Changelog", items)
        {
            Description = data.Product.Tagline,
            Language = "en",
            Authors = [new BevelFeedAuthor(data.Product.Name) { Email = data.Product.ContactEmail }]
        };
    }
}
