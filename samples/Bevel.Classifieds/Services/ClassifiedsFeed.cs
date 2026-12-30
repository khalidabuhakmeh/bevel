using Bevel.Classifieds.Data;
using Microsoft.Extensions.DependencyInjection;

namespace Bevel.Classifieds.Services;

/// <summary>Shared BevelFeed mapped to RSS 2.0, Atom 1.0, and JSON Feed 1.1 for neighborhood listings.</summary>
public static class ClassifiedsFeed
{
    public static BevelFeed Build(IServiceProvider services)
    {
        var data = services.GetRequiredService<ISiteData>();
        var links = services.GetRequiredService<ISiteLinks>();

        var items = data.Listings.Select(listing => new BevelFeedItem(links.To(listing), $"{listing.PriceDisplay} — {listing.Title}")
        {
            Summary = $"{listing.Neighborhood.Name} · {listing.Condition}. {listing.Summary}",
            Published = new DateTimeOffset(listing.PostedDate.ToDateTime(new TimeOnly(12, 0), DateTimeKind.Utc)),
            Authors = [new BevelFeedAuthor(listing.SellerAlias)],
            Categories = [listing.Category.Name, listing.Neighborhood.Name],
            ImageUrl = links.Asset(listing.Image)
        });

        return new BevelFeed($"{data.Board.Name} ({data.Board.City})", items)
        {
            Description = data.Board.Subtitle,
            Language = "en",
            Authors = [new BevelFeedAuthor(data.Board.Name) { Email = data.Board.PostEmail }]
        };
    }
}
