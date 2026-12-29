using Bevel.Classifieds.Data;
using Microsoft.Extensions.DependencyInjection;

namespace Bevel.Classifieds.Services;

public static class ClassifiedsFeed
{
    public static BevelFeed Build(IServiceProvider sp)
    {
        var data = sp.GetRequiredService<ISiteData>();
        var links = sp.GetRequiredService<ISiteLinks>();

        var items = data.Listings.Select(l => new BevelFeedItem(links.To(l), $"{l.PriceDisplay} — {l.Title}")
        {
            Summary = $"{l.Neighborhood.Name} · {l.Condition}. {l.Summary}",
            Published = new DateTimeOffset(l.PostedDate.ToDateTime(new TimeOnly(12, 0), DateTimeKind.Utc)),
            Authors = [new BevelFeedAuthor(l.SellerAlias)],
            Categories = [l.Category.Name, l.Neighborhood.Name],
            ImageUrl = links.Asset(l.Image)
        });

        return new BevelFeed($"{data.Board.Name} ({data.Board.City})", items)
        {
            Description = data.Board.Subtitle,
            Language = "en",
            Authors = [new BevelFeedAuthor(data.Board.Name) { Email = data.Board.PostEmail }]
        };
    }
}
