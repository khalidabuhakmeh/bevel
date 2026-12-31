using Bevel.Podcast.Data;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Bevel.Podcast.Services;

/// <summary>Builds a single BevelFeed mapped to RSS 2.0, Atom 1.0, and JSON Feed 1.1.</summary>
public static class PodcastFeed
{
    public static BevelFeed Build(IServiceProvider services)
    {
        var data = services.GetRequiredService<ISiteData>();
        var links = services.GetRequiredService<ISiteLinks>();
        var env = services.GetRequiredService<IHostEnvironment>();
        var show = data.Show;

        var items = data.Episodes.Select(episode =>
        {
            var audioPath = Path.Combine(env.ContentRootPath, "wwwroot",
                episode.AudioFile.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
            var audioBytes = File.Exists(audioPath) ? new FileInfo(audioPath).Length : 0;

            var authors = episode.Guests is { Count: > 0 }
                ? show.Hosts.Select(host => new BevelFeedAuthor(host.Name))
                    .Concat(episode.Guests.Select(guest => new BevelFeedAuthor(guest.Name) { Url = guest.Website }))
                    .ToList()
                : show.Hosts.Select(host => new BevelFeedAuthor(host.Name)).ToList();

            return new BevelFeedItem(links.To(episode), $"Ep {episode.Number}: {episode.Title}")
            {
                Summary = episode.Summary,
                Published = new DateTimeOffset(episode.Published.ToDateTime(new TimeOnly(12, 0), DateTimeKind.Utc)),
                Authors = authors,
                Categories = episode.Topics,
                ImageUrl = links.Asset(episode.Artwork),
                Enclosure = new BevelFeedEnclosure(links.Asset(episode.AudioFile), "audio/wav", audioBytes)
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
