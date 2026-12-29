using Bevel.Fundraiser.Data;
using Microsoft.Extensions.DependencyInjection;

namespace Bevel.Fundraiser.Services;

public static class FundraiserFeed
{
    public static BevelFeed Build(IServiceProvider sp)
    {
        var data = sp.GetRequiredService<ISiteData>();
        var links = sp.GetRequiredService<ISiteLinks>();

        var items = data.Updates.Select(u => new BevelFeedItem(links.To(u), $"Update #{u.Number}: {u.Title}")
        {
            Summary = u.Summary,
            Published = new DateTimeOffset(u.PostedDate.ToDateTime(new TimeOnly(12, 0), DateTimeKind.Utc)),
            Authors = [new BevelFeedAuthor(data.Campaign.Organizer) { Email = data.Campaign.ContactEmail }],
            ImageUrl = links.Asset(u.Photo)
        });

        return new BevelFeed($"{data.Campaign.Title} — Updates", items)
        {
            Description = data.Campaign.Summary,
            Language = "en",
            Authors = [new BevelFeedAuthor(data.Campaign.ShortName) { Email = data.Campaign.ContactEmail }]
        };
    }
}
