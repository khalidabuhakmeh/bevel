using Bevel.Fundraiser.Data;
using Microsoft.Extensions.DependencyInjection;

namespace Bevel.Fundraiser.Services;

/// <summary>Shared BevelFeed mapped to RSS 2.0, Atom 1.0, and JSON Feed 1.1 for campaign updates.</summary>
public static class FundraiserFeed
{
    public static BevelFeed Build(IServiceProvider services)
    {
        var data = services.GetRequiredService<ISiteData>();
        var links = services.GetRequiredService<ISiteLinks>();

        var items = data.Updates.Select(update => new BevelFeedItem(links.To(update), $"Update #{update.Number}: {update.Title}")
        {
            Summary = update.Summary,
            Published = new DateTimeOffset(update.PostedDate.ToDateTime(new TimeOnly(12, 0), DateTimeKind.Utc)),
            Authors = [new BevelFeedAuthor(data.Campaign.Organizer) { Email = data.Campaign.ContactEmail }],
            ImageUrl = links.Asset(update.Photo)
        });

        return new BevelFeed($"{data.Campaign.Title} — Updates", items)
        {
            Description = data.Campaign.Summary,
            Language = "en",
            Authors = [new BevelFeedAuthor(data.Campaign.ShortName) { Email = data.Campaign.ContactEmail }]
        };
    }
}
