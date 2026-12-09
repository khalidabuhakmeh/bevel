# The Bevel Dispatch

A sample blog built with Bevel: Markdown posts, a CSV-backed releases table, tags, categories, an archive, RSS, a sitemap, share cards, responsive images and Pagefind search. It targets the current repository source through project references, like the other samples. It is not a published package or template.

## Docs

The walkthrough for this sample is the [Blog recipe](https://khalidabuhakmeh.github.io/bevel/recipes/blog/).

## Run it

```sh
# Live in Development at http://localhost:5002 (toolbar and /_bevel dashboard):
dotnet run --launch-profile "SampleBlog (run)"

# Static export into wwwroot/ (git-ignored output), including optimized images, cards and the Pagefind index:
dotnet run -c Release -- --bevel-build

# Skip the Pagefind binary download (offline, CI without network):
Pagefind__Enabled=false dotnet run -c Release -- --bevel-build
```

`BEVEL_PATH_BASE` and `BEVEL_SITE_URL` are not read by this sample; it is exported for the site root.

In your IDE, choose **SampleBlog (run)** or **SampleBlog (watch)**. Both enable Development; port 5002 avoids macOS AirPlay's use of port 5000. In Development there is no search index until you export once, so the masthead shows a small hint instead of the search box.

## What is where

| Path | What |
| --- | --- |
| `Data/Posts/` | Markdown posts (front matter plus body). Drafts are left out of the build. |
| `Data/Authors/`, `Data/Navigation/`, `Data/Site/` | `authors.json`, `navigation.xml`, `site.yaml`. |
| `Data/Releases/` | CSV of .NET releases, loaded by a custom loader. |
| `Data/Metrics/` | Build-time site metrics (post and word counts). |
| `Pages/` | One Razor page per route: home, post, tag, category, archive, releases, about, 404. |
| `Components/` | Layout, `PostCard`, `BuildFooter`, `Icon`, `Mascot`. |
| `Services/PostTaxonomy.cs` | Tags, categories and archive months. |
| `wwwroot/css/site.css` | The whole design system; tokens are at the top. |
| `wwwroot/img/` | `about-hero.jpg` (optimized by `<BevelImage>`), the gem logo and favicon. |
| `PRODUCT.md`, `DESIGN.md` | Product and design context for the sample. |

## Routes

`/`, `/page/{n}`, `/posts/{slug}`, `/tags/{slug}`, `/categories/{slug}`, `/archive/{month}`, `/releases`, `/about`, `/404.html`, `/rss.xml`, `/sitemap.xml`, `/search-index.json`, `/cards/home.png`, `/cards/{slug}.png`. `/api/search` stays a live endpoint.

## Which Bevel features it uses

| Feature | Where |
| --- | --- |
| Datasets and loaders | Posts, authors, navigation, site config, metrics and releases under `Data/`; `DataStartup.cs` |
| Typed links | `ISiteLinks` in pages and components |
| Static routes | `MapStatic`, `MapStaticPaged` (home pagination) and `MapStatic` over collections for posts, tags, categories and archive, all in `Program.cs` |
| Markdown | `SiteMarkdown.cs`, post bodies |
| Images | `<BevelImage>` on the About hero (responsive WebP variants) |
| Social cards | `AddBevelSocialCards`, `MapSocialCards<BlogPost>`, `MapSocialCard("/cards/home.png")` |
| Pagefind | `<PagefindSearch Mode="Modal">` in `MainLayout.razor` |
| Structured data | `AddBevelStructuredData` |
| Feeds | RSS via `MapRssFeed` (Bevel.Feeds), sitemap via core `MapSitemap` |
| Build info | `Data.Build` in `BuildFooter.razor` |
| Dev tools | Built-in panels at `/_bevel` in Development |

## Known limits

- Pagefind needs its binary (downloaded on first export). Offline, search is unavailable and the export reports it.
- The export reports a `BEVEL121` recommendation (missing `Article.dateModified` and `Article.image`).
