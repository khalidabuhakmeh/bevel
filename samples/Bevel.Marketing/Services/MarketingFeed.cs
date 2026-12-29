using Bevel.Marketing.Data;
using Microsoft.Extensions.DependencyInjection;

namespace Bevel.Marketing.Services;

public static class MarketingFeed
{
    public static BevelFeed Build(IServiceProvider sp)
    {
        var data = sp.GetRequiredService<ISiteData>();
        var links = sp.GetRequiredService<ISiteLinks>();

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
