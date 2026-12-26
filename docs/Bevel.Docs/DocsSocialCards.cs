using Bevel.Docs.Components;
using Bevel.Docs.Data;
using Bevel.SocialCards;

namespace Bevel.Docs;

/// <summary>Open Graph social cards for the docs site: options, and the routes that render each card at export time.</summary>
public static class DocsSocialCards
{
    /// <summary>Fonts, the reusable High-Vis <c>DocsCard</c> and <c>HeroCard</c> templates, and the fallback image.</summary>
    public static IServiceCollection AddDocsSocialCards(this IServiceCollection services)
    {
        return services.AddBevelSocialCards(o =>
        {
            o.SiteName = "Bevel docs";
            o.Fonts.Add(new SocialCardFont("JetBrains Mono", "wwwroot/fonts/JetBrainsMono-Bold.woff2", Weight: "700"));
            o.UseTemplate<DocsCard>();
            o.Stylesheets.Add("cards/docs-card.css");
            o.Stylesheets.Add("cards/hero.css"); // styles the HeroCard template (only its own classes)
            o.AddTemplate<HeroCard>("hero");
            o.DefaultImage = "/img/github-social-card.png"; // existing hand-made site card
            o.DefaultImageWidth = 1280;
            o.DefaultImageHeight = 640;
        });
    }

    /// <summary>
    ///     One card per doc page or folder landing (<c>/cards/{CardSlug}.png</c>), plus the home hero card, the
    ///     shared <c>docs.png</c> and <c>blog.png</c> indexes, and one card per visible blog post.
    /// </summary>
    public static WebApplication MapDocsSocialCards(this WebApplication app)
    {
        // Recipe: ogImage set -> null (skip; SocialCardMeta uses Src=ogImage); `card:` front matter overrides; else title + description.
        app.MapSocialCards<DocPage>("/cards/{CardSlug}.png", PagesAndFolders, CardForPage);

        app.MapSocialCard("/cards/home.png", static sp => CardForHome(sp.GetRequiredService<ISiteData>()))
            .UseTemplate<HeroCard>();

        app.MapSocialCard("/cards/docs.png", static _ => new DocsCardData
        {
            Title = "Bevel documentation",
            Description = "Guides, reference and tutorials for building static sites with ASP.NET Core.",
            Kind = "DOCS",
            Section = "DOCUMENTATION",
            StatusBadge = "STATIC HTML",
            FooterSlab = "$ dotnet new bevel",
            FooterLabel = "Bevel docs",
        });

        app.MapSocialCard("/cards/blog.png", static _ => new DocsCardData
        {
            Title = "Bevel Blog",
            Description = "Articles, architecture notes, and release updates for static sites with ASP.NET Core.",
            Tags = ["Blog", "ASP.NET Core"],
            Kind = "BLOG",
            Section = "DISPATCH",
            StatusBadge = "ARTICLES",
            FooterSlab = "> razor in. plain html out.",
            FooterLabel = "Bevel blog",
        });

        app.MapSocialCard("/cards/services.png", static _ => new DocsCardData
        {
            Title = ".NET Consulting Services",
            Description = "Static website development, ASP.NET Core docs portals, and DocFX or CMS migrations for .NET teams.",
            Tags = ["Consulting", "ASP.NET Core"],
            Kind = "SERVICES",
            Section = "STATIC-FIRST .NET",
            StatusBadge = "FIXED SCOPE",
            FooterSlab = "/services/",
            FooterLabel = "Bevel",
        });

        var includeUpcoming = app.Environment.IsDevelopment();
        app.MapSocialCards<BlogPost>("/cards/blog/{Slug}.png",
            (ISiteData data) => BlogVisibility.Visible(data.Blog, includeUpcoming),
            CardForPost);

        return app;
    }

    private static IEnumerable<DocPage> PagesAndFolders(ISiteData data) =>
        data.Docs.Where(static p => p.Kind is DocKind.Page or DocKind.Folder);

    private static SocialCardData? CardForPost(BlogPost post)
    {
        if (post.OgImage is not null) return null;
        if (post.Card is not null) return post.Card;

        return new DocsCardData
        {
            Title = post.Title,
            Description = PlainText(post.Description),
            Date = post.Date.ToDateTime(TimeOnly.MinValue),
            Tags = post.TagList.Count > 0 ? [.. post.TagList] : ["Blog"],
            Kind = "BLOG",
            Section = post.TagList.Count > 0 ? post.TagList[0] : "DISPATCH",
            StatusBadge = $"{post.ReadMinutes} MIN READ",
            FooterSlab = post.Date.ToString("MMM d, yyyy", System.Globalization.CultureInfo.InvariantCulture) + "  ·  " + post.AuthorName,
            FooterLabel = "Bevel blog",
        };
    }

    private static SocialCardData? CardForPage(DocPage doc)
    {
        if (doc.OgImage is not null) return null;
        if (doc.Card is not null) return doc.Card;

        var tags = new List<string>();
        if (doc.SectionTitle.Length > 0) tags.Add(doc.SectionTitle);
        if (!string.IsNullOrWhiteSpace(doc.Folder) && !doc.Folder.Equals(doc.Section, StringComparison.OrdinalIgnoreCase))
        {
            tags.Add(FormatFolderTag(doc.Folder));
        }

        var statusBadge = !string.IsNullOrWhiteSpace(doc.Label)
            ? doc.Label.Trim()
            : !string.IsNullOrWhiteSpace(doc.Since)
                ? $"SINCE {doc.Since.Trim()}"
                : "STATIC HTML";

        var route = string.IsNullOrWhiteSpace(doc.Url) ? "/" : doc.Url.TrimEnd('/');
        if (route.Length == 0) route = "/";

        return new DocsCardData
        {
            Title = doc.Title,
            Description = PlainText(doc.Description),
            Tags = [.. tags],
            Kind = "DOCS",
            Section = doc.SectionTitle.Length > 0 ? doc.SectionTitle : "DOCUMENTATION",
            StatusBadge = statusBadge,
            FooterSlab = route,
            FooterLabel = "Bevel docs",
        };
    }

    private static SocialCardData CardForHome(ISiteData data)
    {
        var home = data.Docs.First(static p => p.Kind == DocKind.Home);
        if (home.Card is not null) return home.Card;

        return new DocsCardData
        {
            Title = home.Title,
            Description = PlainText(home.Description),
            Kind = "DOCS",
            Section = "ASP.NET CORE STATIC SITES",
            StatusBadge = "BUILD-TIME HTML",
            FooterSlab = "> razor in. plain html out.",
            FooterLabel = "Bevel docs",
        };
    }

    /// <summary>Formats folder slugs like <c>bevel-markdown</c> as <c>Bevel.Markdown</c> for card tag chips.</summary>
    private static string FormatFolderTag(string folder) =>
        folder.StartsWith("bevel-", StringComparison.OrdinalIgnoreCase)
            ? "Bevel." + folder["bevel-".Length..]
            : folder.Replace('-', ' ');

    /// <summary>Strips inline-code and bold markers; cards render plain text.</summary>
    private static string PlainText(string markdown) => markdown.Replace("`", "").Replace("**", "");
}
