using Bevel.Band.Data;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Bevel.Band.Services;

/// <summary>Shared BevelFeed mapped to RSS 2.0, Atom 1.0, and JSON Feed 1.1.</summary>
public static class BandFeed
{
    public static BevelFeed Build(IServiceProvider sp)
    {
        var data = sp.GetRequiredService<ISiteData>();
        var links = sp.GetRequiredService<ISiteLinks>();
        var env = sp.GetRequiredService<IHostEnvironment>();

        var items = data.Releases.Select(r =>
        {
            var audioPath = Path.Combine(env.ContentRootPath, "wwwroot",
                r.AudioPreview.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
            var length = File.Exists(audioPath) ? new FileInfo(audioPath).Length : 0;

            return new BevelFeedItem(links.To(r), $"{r.CatalogNumber}: {r.Title} ({r.Format})")
            {
                Summary = r.Summary,
                Published = new DateTimeOffset(r.ReleaseDate.ToDateTime(new TimeOnly(12, 0), DateTimeKind.Utc)),
                Authors = [new BevelFeedAuthor(data.Band.Name)],
                Categories = [r.Format, r.Label],
                ImageUrl = links.Asset(r.CoverImage),
                Enclosure = new BevelFeedEnclosure(links.Asset(r.AudioPreview), "audio/wav", length)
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
