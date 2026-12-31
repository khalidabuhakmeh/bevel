---
title: Build a blog
description: Build a blog with Markdown posts, authors, drafts, paging, tags, RSS and a sitemap by following samples/Bevel.SampleBlog.
order: 1
since: "0.1"
---

Start a blog from the `bevel-blog` template. These four commands install it, create the site and run it live.

```bash title="Terminal"
dotnet new install Bevel.Templates
dotnet new bevel-blog -n MyBlog
cd MyBlog
dotnet watch
```

> [!TIP]
> Want one-click deploy? Fork or generate a repository from [`bevel-blog-starter`](https://github.com/khalidabuhakmeh/bevel-blog-starter). It ships pre-configured for GitHub Pages, GitLab Pages, Netlify, and Cloudflare with theme and color settings in `Data/Site/site.yaml`.

The template gives you a starter blog. This page walks through the bigger [`samples/Bevel.SampleBlog`](https://github.com/khalidabuhakmeh/bevel/tree/main/samples/Bevel.SampleBlog), which also includes <xref:extensions/bevel-editor> for editing posts and data right from the browser:

```bash title="Terminal"
dotnet watch --project samples/Bevel.SampleBlog
```

## The post record

You describe a post once. Bevel reads each `.md` file, binds the front matter to this record, and generates `data.Posts`.

<<< @/samples/Bevel.SampleBlog/Data/Posts/BlogPost.cs#post-record

- `./**/*.md` finds `getting-started.md` and also `<slug>/index.md`, so a post can keep its images beside it.
- `Slug` comes from the file name, or the folder name for `index.md`. `[Unique]` fails the build when two posts share one.
- `[Reference("Authors")]` turns `authorId: khalid` in the front matter into a full `Author`.
- `[GroupBy…]` builds tag, category and month datasets. See <xref:recipes/tags-and-archives>.
- `RawMarkdown` holds the post body. Bevel does not render Markdown. The optional <xref:extensions/bevel-markdown> package does, or you can bring your own renderer.
- `WordCount` and `ReadingMinutes` have defaults, so front matter does not have to supply them. A processor fills them.

A post file looks like this:

```markdown title="Data/Posts/getting-started-with-bevel.md"
---
title: Getting Started with Bevel and ASP.NET Core
date: 2026-11-25
authorId: khalid
summary: >-
  How Bevel turns build-time data and Razor components into static
  HTML pages.
tags: [aspnetcore, bevel, razor]
category: Guides
featured: true
contributors: [ada]
---
You shouldn't have to leave ASP.NET Core to build a static site.
```

## Authors and site settings

Smaller datasets sit next to the posts: `Data/Authors/authors.json` fills `data.Authors`, and `Data/Site/site.yaml` fills a single `data.Site` object (in `bevel-blog`, the site address uses `BevelOptions.SiteUrl` in `Program.cs`):

```json title="Data/Authors/authors.json"
[
  { "id": "khalid", "name": "Khalid Abuhakmeh" }
]
```

```yaml title="Data/Site/site.yaml"
title: The Bevel Dispatch
description: Essays on ASP.NET Core.
```

## Releases from a CSV file

The sample's `/releases` page is not Markdown. `Data/Releases/dotnet-releases.csv` holds the .NET release history, and `DotNetReleasesLoader` turns it into a typed list at build time. See <xref:content/loaders> for how a loader works.

<Screenshot Src="/img/samples/blog-releases-light.png" Dark="/img/samples/blog-releases-dark.png" Alt="The Bevel Dispatch .NET release history page. A table lists each release with its date and support phase, marked with STS, LTS and support badges." Caption="The /releases page of the sample, built from the CSV file." />

## Drafts and build-time work

A processor changes posts while Bevel builds the data. The sample uses three. One removes drafts, one pulls the first paragraph, and one counts words.

<<< @/samples/Bevel.SampleBlog/Data/Posts/PostProcessors.cs#drop-drafts

> [!WARNING]
> Debug builds run build-time code as `Development`, so drafts stay. Release builds run as `Production`, so drafts go. Always export with `-c Release`. See <xref:reference/cli-and-environment>.

## Routes

You declare every URL in `Program.cs`, once.

<<< @/samples/Bevel.SampleBlog/Program.cs#routes

- `MapStaticPaged` serves page 1 at `/` and the rest at `/page/{PageNumber}`.
- `MapStatic<PostPage>("/posts/{Slug}", ...)` makes one page for each post. `{Slug}` binds to the item's `Slug`.
- Tag, category and archive pages come from the group datasets.

## Render the Markdown

The post page calls `Render` once and gives the result to `<TableOfContents>` and `<MarkdownContent>`, so heading ids always match. Excerpt, word count and reading time are `Bevel.Markdown` processors on the record. Using `Bevel.Markdown` is the fast path. The package is optional, so you can bring your own pipeline instead (see <xref:recipes/markdown-extensions>).

The processors sit on the post record. Each one reads `RawMarkdown` at build time:

<<< @/samples/Bevel.SampleBlog/Data/Posts/BlogPost.cs#post-record

The page renders once and shares the result:

<<< @/samples/Bevel.SampleBlog/Pages/PostPage.razor#render

See <xref:extensions/bevel-markdown> for setup and <xref:extensions/bevel-markdown/service> for the service.

<Screenshot Src="/img/samples/blog-post-light.png" Dark="/img/samples/blog-post-dark.png" Alt="The post Getting Started with Bevel and ASP.NET Core. Below the title is an On this page list, then the intro, a numbered list and the first code block." Caption="A rendered post page. The on-this-page list comes from the same Render call." />

Images in a post folder are served and exported with an asset folder:

```csharp title="Program.cs"
options.AssetFolders.Add(new(
    "Data/Posts",
    "/posts",
    "*.png",
    "*.jpg",
    "*.svg",
    "*.webp"));
```

Only files that match a pattern are published. `index.md` is never served.

## Feeds, sitemap and search

Routes that are not pages return `BevelResults.Xml(...)` or `BevelResults.Json(...)`. The sample writes `/rss.xml`, `/sitemap.xml` and `/search-index.json` this way. The RSS feed uses the optional Bevel.Feeds package, and the sitemap uses core `MapSitemap`. Both read `BevelOptions.SiteUrl`.

```csharp title="Program.cs" nocompile
app.MapRssFeed("/rss.xml", sp =>
{
    var data = sp.GetRequiredService<ISiteData>();
    var links = sp.GetRequiredService<ISiteLinks>();
    return new BevelFeed(data.Site.Title,
        data.Posts.Select(p =>
            new BevelFeedItem(links.To(p), p.Title)));
});

app.MapSitemap();
```

See <xref:extensions/bevel-feeds> for Atom, JSON Feed and the URL rule. For the search file, see <xref:recipes/search-index>.

## Structured data

<Since Version="0.7" />

To add JSON-LD for each post (an `Article` with its author and a breadcrumb trail), use the opt-in `Bevel.StructuredData` package. See <xref:extensions/bevel-structureddata/usage>.

## Export and deploy

```bash title="Terminal"
dotnet run -c Release --project samples/Bevel.SampleBlog \
    -- --bevel-build
```

The sample exports into its `wwwroot` folder. Deploy that folder to any static host. See <xref:reference/cli-and-environment> for output folders.

## Related

- <xref:recipes/tags-and-archives>
- <xref:recipes/search-index>
- <xref:recipes/markdown-extensions>
- <xref:extensions/bevel-markdown>
- <xref:community/starters>
- <xref:reference/templates>
