using Bevel.Docs.Components;
using Bevel.Docs.Data;
using Bevel.Docs.Pages;
using Bevel.SocialCards;

namespace Bevel.Docs;

/// <summary>Open Graph social cards for the docs site: options, and the routes that render each card at export time.</summary>
public static class DocsSocialCards
{
    /// <summary>Styles, fonts, the named <c>hero</c> template, and the hand-made fallback image.</summary>
    public static IServiceCollection AddDocsSocialCards(this IServiceCollection services)
    {
        return services.AddBevelSocialCards(o =>
        {
            o.Style = SocialCardStyles.Bevel;
            o.SiteName = "Bevel docs";
            o.Fonts.Add(new SocialCardFont("JetBrains Mono", "wwwroot/fonts/JetBrainsMono-Bold.woff2", Weight: "700"));
            o.Stylesheets.Add("cards/hero.css"); // styles the HeroCard template (only its own classes)
            o.AddTemplate<HeroCard>("hero");
            o.DefaultImage = "/img/github-social-card.png"; // existing hand-made site card
            o.DefaultImageWidth = 1280;
            o.DefaultImageHeight = 640;
        });
    }

    /// <summary>
    ///     One card per doc page or folder landing (<c>/cards/{CardSlug}.png</c>), plus the home hero card and the
    ///     shared <c>docs.png</c> used by section indexes.
    /// </summary>
    public static WebApplication MapDocsSocialCards(this WebApplication app)
    {
        // Recipe: ogImage set -> null (skip; SocialCardMeta uses Src=ogImage); `card:` front matter overrides; else title + description.
        app.MapSocialCards<DocPage>("/cards/{CardSlug}.png", PagesAndFolders, CardForPage);

        app.MapSocialCard("/cards/home.png", static sp => CardForHome(sp.GetRequiredService<ISiteData>()))
            .UseTemplate<HeroCard>();

        app.MapSocialCard("/cards/docs.png", static _ => new SocialCardData
        {
            Title = "Bevel documentation",
            Description = "Guides, reference and tutorials for building static sites with ASP.NET Core.",
        });

        app.MapSocialCard("/cards/blog.png", static _ => new SocialCardData
        {
            Title = "Bevel Blog",
            Description = "Articles, architecture notes, and release updates for static sites with ASP.NET Core.",
            Tags = ["Blog"],
        });

        var includeUpcoming = app.Environment.IsDevelopment();
        app.MapSocialCards<BlogPost>("/cards/blog/{Slug}.png",
            (ISiteData data) => BlogVisibility.Visible(data.Blog, includeUpcoming),
            CardForPost);

        return app;
    }

    private static IEnumerable<DocPage> PagesAndFolders(ISiteData data) =>
        data.Docs.Where(static p => p.Kind is DocKind.Page or DocKind.Folder);

    private static SocialCardData? CardForPost(BlogPost post) =>
        post.OgImage is not null
            ? null
            : post.Card ?? new SocialCardData
            {
                Title = post.Title,
                Description = PlainText(post.Description),
                Date = post.Date.ToDateTime(TimeOnly.MinValue),
                Tags = post.TagList.Count > 0 ? [.. post.TagList] : ["Blog"],
            };

    private static SocialCardData? CardForPage(DocPage doc) =>
        doc.OgImage is not null
            ? null
            : doc.Card ?? new SocialCardData
            {
                Title = doc.Title,
                Description = PlainText(doc.Description),
                Tags = doc.SectionTitle.Length > 0 ? [doc.SectionTitle] : [],
            };

    private static SocialCardData CardForHome(ISiteData data)
    {
        var home = data.Docs.First(static p => p.Kind == DocKind.Home);
        return home.Card ?? new SocialCardData { Title = home.Title, Description = PlainText(home.Description) };
    }

    /// <summary>Strips inline-code and bold markers; cards render plain text.</summary>
    private static string PlainText(string markdown) => markdown.Replace("`", "").Replace("**", "");
}
