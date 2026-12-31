using Bevel.Band.Data;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Bevel.Band.Services;

/// <summary>Shared BevelFeed mapped to RSS 2.0, Atom 1.0, and JSON Feed 1.1.</summary>
public static class BandFeed
{
    public static BevelFeed Build(IServiceProvider services)
    {
        var data = services.GetRequiredService<ISiteData>();
        var links = services.GetRequiredService<ISiteLinks>();
        var env = services.GetRequiredService<IHostEnvironment>();

        var items = data.Releases.Select(release =>
        {
            var audioPath = Path.Combine(env.ContentRootPath, "wwwroot",
                release.AudioPreview.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
            var audioBytes = File.Exists(audioPath) ? new FileInfo(audioPath).Length : 0;

            return new BevelFeedItem(links.To(release), $"{release.CatalogNumber}: {release.Title} ({release.Format})")
            {
                Summary = release.Summary,
                Published = new DateTimeOffset(release.ReleaseDate.ToDateTime(new TimeOnly(12, 0), DateTimeKind.Utc)),
                Authors = [new BevelFeedAuthor(data.Band.Name)],
                Categories = [release.Format, release.Label],
                ImageUrl = links.Asset(release.CoverImage),
                Enclosure = new BevelFeedEnclosure(links.Asset(release.AudioPreview), "audio/wav", audioBytes)
            };
        });

        return new BevelFeed($"{data.Band.Name} — Releases", items)
        {
            Description = data.Band.Tagline,
            Language = "en",
            Authors = [new BevelFeedAuthor(data.Band.Name) { Email = data.Band.PressEmail }]
        };
    }
}
