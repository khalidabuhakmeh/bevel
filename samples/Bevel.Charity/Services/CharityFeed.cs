using Bevel.Charity.Data;
using Microsoft.Extensions.DependencyInjection;

namespace Bevel.Charity.Services;

public static class CharityFeed
{
    public static BevelFeed Build(IServiceProvider sp)
    {
        var data = sp.GetRequiredService<ISiteData>();
        var links = sp.GetRequiredService<ISiteLinks>();

        var items = data.Programs.Select(p => new BevelFeedItem(links.To(p), p.Title)
        {
            Summary = p.Summary,
            Published = new DateTimeOffset(p.UpdatedDate.ToDateTime(new TimeOnly(12, 0), DateTimeKind.Utc)),
            Authors = [new BevelFeedAuthor(data.Org.Name) { Email = data.Org.Email }],
            Categories = [p.Region],
            ImageUrl = links.Asset(p.Image)
        });

        return new BevelFeed($"{data.Org.Name} — Programs & Field Updates", items)
        {
            Description = data.Org.Tagline,
            Language = "en",
            Authors = [new BevelFeedAuthor(data.Org.Name) { Email = data.Org.Email }]
        };
    }
}
