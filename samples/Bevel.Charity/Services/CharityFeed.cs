using Bevel.Charity.Data;
using Microsoft.Extensions.DependencyInjection;

namespace Bevel.Charity.Services;

/// <summary>Shared BevelFeed mapped to RSS 2.0, Atom 1.0, and JSON Feed 1.1 for restoration programs.</summary>
public static class CharityFeed
{
    public static BevelFeed Build(IServiceProvider services)
    {
        var data = services.GetRequiredService<ISiteData>();
        var links = services.GetRequiredService<ISiteLinks>();

        var items = data.Programs.Select(program => new BevelFeedItem(links.To(program), program.Title)
        {
            Summary = program.Summary,
            Published = new DateTimeOffset(program.UpdatedDate.ToDateTime(new TimeOnly(12, 0), DateTimeKind.Utc)),
            Authors = [new BevelFeedAuthor(data.Org.Name) { Email = data.Org.Email }],
            Categories = [program.Region],
            ImageUrl = links.Asset(program.Image)
        });

        return new BevelFeed($"{data.Org.Name} — Programs & Field Updates", items)
        {
            Description = data.Org.Tagline,
            Language = "en",
            Authors = [new BevelFeedAuthor(data.Org.Name) { Email = data.Org.Email }]
        };
    }
}
