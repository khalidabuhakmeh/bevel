using Bevel.Podcast.Data;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Bevel.Podcast.Services;

/// <summary>Builds a single BevelFeed mapped to RSS 2.0, Atom 1.0, and JSON Feed 1.1.</summary>
public static class PodcastFeed
{
    public static BevelFeed Build(IServiceProvider sp)
    {
        var data = sp.GetRequiredService<ISiteData>();
        var links = sp.GetRequiredService<ISiteLinks>();
        var env = sp.GetRequiredService<IHostEnvironment>();
        var show = data.Show;

        var items = data.Episodes.Select(ep =>
        {
            var audioPath = Path.Combine(env.ContentRootPath, "wwwroot",
                ep.AudioFile.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
            var length = File.Exists(audioPath) ? new FileInfo(audioPath).Length : 0;

            var authors = ep.Guests is { Count: > 0 }
                ? show.Hosts.Select(h => new BevelFeedAuthor(h.Name))
                    .Concat(ep.Guests.Select(g => new BevelFeedAuthor(g.Name) { Url = g.Website }))
                    .ToList()
                : show.Hosts.Select(h => new BevelFeedAuthor(h.Name)).ToList();

            return new BevelFeedItem(links.To(ep), $"Ep {ep.Number}: {ep.Title}")
            {
                Summary = ep.Summary,
                Published = new DateTimeOffset(ep.Published.ToDateTime(new TimeOnly(12, 0), DateTimeKind.Utc)),
                Authors = authors,
                Categories = ep.Topics,
                ImageUrl = links.Asset(ep.Artwork),
                Enclosure = new BevelFeedEnclosure(links.Asset(ep.AudioFile), "audio/wav", length)
            };
        });

        return new BevelFeed(show.Title, items)
        {
            Description = show.Description,
            Language = show.Language,
            ImageUrl = links.Asset(show.CoverImage),
            Authors = [new BevelFeedAuthor(show.Title) { Email = show.Email }]
        };
    }
}
