---
title: Use it
description: Map social cards, understand card data and precedence, add the meta tags, and follow recipes for a blog, per-page overrides, and special pages.
order: 2
since: "0.6"
---

Map social card routes for your datasets and single pages, control card data precedence, and emit Open Graph meta tags in your layout.

## Map cards

`MapSocialCards<TItem>(pattern, items, selector)` takes the same route pattern and items delegate as `MapStatic`. Route
tokens bind to item properties. The **selector** is the only place card data comes from:

| Selector returns | Result                                                     |
|------------------|------------------------------------------------------------|
| `SocialCardData` | One image at the item's route.                             |
| `null`           | The item is skipped: no route, no image, nothing exported. |

Bevel never looks at properties on your model by itself. You decide what goes on the card, and a `null` from the
selector is how you skip a page, for example one with a hand-made image
(see <xref:extensions/bevel-socialcards/usage#hand-made-images-for-some-pages>).

`MapSocialCard(route, selector)` maps a single route such as `/cards/home.png`. Its selector gets the `IServiceProvider`
and must return data, because a single route cannot be skipped. Remove the mapping to skip it.

A catch-all token must be the whole last segment. ASP.NET Core routing does not allow a suffix on a catch-all, so put
the extension in the item value or use a flat token such as `{Slug}`.

```csharp nocompile
// ok
app.MapSocialCards<Doc>("/cards/{*Path}", items, selector);
// rejected: a suffix after a catch-all
app.MapSocialCards<Doc>("/cards/{*Path}.png", items, selector);
```

Both methods return a `SocialCardMappingBuilder`. Configure it right after mapping:

```csharp nocompile
app.MapSocialCards<Post>("/cards/{Slug}.png", items, selector)
    .UseTemplate<HeroCard>()
    .WithStyle(SocialCardStyles.Bevel)
    .WithBackground("cards/hero-bg.png")
    .WithStylesheet("cards/hero.css")
    .WithDefaults(new SocialCardData { SiteName = "My blog" });
```

| Method                 | Sets, for this mapping only                                                 |
|------------------------|-----------------------------------------------------------------------------|
| `UseTemplate<T>()`     | The template component. `T` must derive from `SocialCardComponent`.         |
| `WithStyle(style)`     | A style preset, by `SocialCardStyle` or name.                               |
| `WithBackground(path)` | A background image.                                                         |
| `WithStylesheet(path)` | An extra stylesheet. Repeatable.                                            |
| `WithDefaults(data)`   | Defaults for `SiteName`, `Dir`, `Layout` and so on.                         |
| `WithName(name)`       | A name, for [several mappings of one type](#several-mappings-for-one-type). |
| `Endpoint`             | The underlying route conventions (filters, metadata).                       |

### Several mappings for one type

When two mappings generate a card for the same item, `<SocialCardMeta Item=... />` cannot know which to link and fails
with [[BEVEL109]]. Name the mappings and pass the name:

```csharp nocompile
app.MapSocialCards<Post>("/cards/hero/{Slug}.png", items, hero)
    .WithName("hero");
app.MapSocialCards<Post>("/cards/plain/{Slug}.png", items, plain)
    .WithName("plain");
```

```razor nocompile
<SocialCardMeta Item="Post" Mapping="hero" />
```

## Card data

`SocialCardData` is one record that the selector returns, the template renders and, if you want, a content author writes
in front matter.

| Member        | Notes                                                          |
|---------------|----------------------------------------------------------------|
| `Title`       | Required. A blank title fails with [[BEVEL103]].               |
| `Description` | Shown under the title.                                         |
| `Date`        | Shown in the footer.                                           |
| `Tags`        | Chips in the footer.                                           |
| `SiteName`    | Footer text. Inherits the site option.                         |
| `Template`    | Name of a registered template. `default` is the site template. |
| `Style`       | Name of a style preset.                                        |
| `Background`  | Background image path.                                         |
| `Stylesheets` | Extra stylesheet paths, appended last.                         |
| `Dir`         | `auto` (default), `ltr` or `rtl`.                              |
| `Layout`      | A `SocialCardLayout`.                                          |

`SocialCardLayout` holds switches. Every member is nullable and `null` means "inherit":

| Member                               | Built-in value                                     |
|--------------------------------------|----------------------------------------------------|
| `LogoPosition`                       | `TopLeft` (also `None`, `TopRight`, `BottomRight`) |
| `ShowFooter`, `ShowTags`, `ShowDate` | `true`                                             |
| `TitleMaxLines`                      | `3`                                                |
| `DescriptionMaxLines`                | `2`                                                |

`Title`, `Description`, `Date` and `Tags` are never defaulted. Everything else can be left unset. To see these layout
switches on a card as you flip them, use the [builder](/extensions/bevel-socialcards/builder/).

## What wins: precedence

Each member resolves on its own. The first level that sets it wins.

| Level       | Where you set it                                                                        |
|-------------|-----------------------------------------------------------------------------------------|
| 1. Card     | The data the selector returns (or front matter).                                        |
| 2. Mapping  | `WithDefaults`, then `UseTemplate`, `WithStyle`, `WithBackground`.                      |
| 3. Site     | `BevelSocialCardOptions`: `Defaults`, `UseTemplate`, `Style`, `Background`, `SiteName`. |
| 4. Built-in | The `DefaultSocialCard` template and `SocialCardLayout.BuiltIn`.                        |

This applies to `Template`, `Style`, `Background`, `SiteName`, `Dir` and each `Layout` member separately. A card
overrides one member and keeps the rest:

```csharp title="Program.cs" nocompile
app.MapSocialCards<Post>("/cards/{Slug}.png", items,
    (post, services) => new SocialCardData
    {
        Title = post.Title,
        Layout = new() { ShowTags = false }
    });
```

Only `ShowTags` changes; the logo, footer and line limits still come from the mapping, the site or the built-in values.

A card's `Template` name beats a mapping's `UseTemplate<T>()` with no exception. A page can therefore choose another
design than the mapping default.

**Stylesheets append; they never replace.** They load in this order, and later rules win through the cascade:

1. The package `social-card.css`, then the style preset's CSS (both skipped when a template turns off base styles).
2. Site `Stylesheets`.
3. Mapping `WithStylesheet` calls.
4. The card's `Stylesheets`.

An explicit `Background` (card, mapping or site) is emitted after every stylesheet, so a stylesheet cannot hide it.

**Card data resolves in `wwwroot` only.** A `Background` or `Stylesheets` value that comes from the card (front matter,
or what a selector returns) must be a plain relative path under `wwwroot`, such as `cards/bg.png`. A path that climbs
out, names another folder, or contains characters outside letters, digits, `- _ . / @` and space fails
with [[BEVEL110]]. Paths you set in code (`o.Background`, `o.Stylesheets`, the mapping builder) are looked up in
`wwwroot` first and then the content root.

## In dev tools

<Since Version="0.7" />

In Development, the dev tools toolbar has a **Social cards** badge. On a page with a card mapping it shows the mapping,
the card route pattern, the card size and a link to the card image. On the `/_bevel` page it lists every mapping and
single-card route, the cache setting and the cache folder. The panel id is `socialcards.card`.
See <xref:help/dev-tools>.

## Add the meta tags

`<SocialCardMeta />` writes `og:image`, its width, height and type, `twitter:card` and `twitter:image`. Put it where
your page's head content goes.

| Parameter         | Use it for                                                                                                            |
|-------------------|-----------------------------------------------------------------------------------------------------------------------|
| `Item`            | An item covered by a `MapSocialCards` mapping.                                                                        |
| `Route`           | A route made by `MapSocialCard`, such as `/cards/blog.png`. The way to share one card across paged and archive pages. |
| `Src`             | A fallback image for the page, such as a hand-made one.                                                               |
| `Width`, `Height` | The size of `Src`, when you know it.                                                                                  |
| `Alt`             | Written as `og:image:alt` and `twitter:image:alt`.                                                                    |
| `Mapping`         | The name of one mapping when several generate the item.                                                               |

The image comes from the first match: the generated card for `Item` or `Route`, then `Src`, then `DefaultImage` from the
options, then nothing (no tags at all). Set `SiteUrl` so the URL is absolute; without it Bevel logs one warning and
writes a relative URL that many scrapers ignore. Set either `Item` or `Route`, not both.

```csharp title="Program.cs" nocompile
builder.Services.AddBevel(o =>
{
    o.SiteUrl = "https://example.com";
});
```

## Structured data

<Since Version="0.7" />

Most link previews use HTML metadata such as Open Graph, like the tags above; Discord also documents a top-level JSON-LD
`VideoObject` path for video previews ([Discord](https://docs.discord.com/developers/link-previews/overview)). JSON-LD
therefore does not replace Open Graph metadata. If you also use `Bevel.StructuredData`, its `ImageResolver` option can
reuse a page's card as the `image` of its article or event.
See <xref:extensions/bevel-structureddata/usage#image-from-socialcards>.

## Recipes

The recipes below build on the sections above.

### A blog, start to finish

```csharp title="Program.cs" nocompile
using Bevel.SocialCards;

builder.Services.AddBevelSocialCards(o =>
{
    o.Style = SocialCardStyles.Bevel;
    o.SiteName = "My blog";
});

app.MapSocialCards<Post>(
    "/cards/{Slug}.png",
    (IPosts posts) => posts.Items,
    post => new SocialCardData
    {
        Title = post.Title,
        Description = post.Summary,
        Date = post.Date,
        Tags = post.Tags,
    });
```

This recipe builds social cards for a blog from start to finish. The sections after it add variations.

::: steps

### Add the package and register it

Add the package, then call `AddBevelSocialCards` as above.

```bash title="Terminal"
dotnet add package Bevel.SocialCards
```

### Map one card per post

`MapSocialCards` makes `/cards/{Slug}.png` for every post the delegate returns. The selector builds the card from your
own model.

### Link the card from the page

Put the tag in the post page's head content. Set `SiteUrl` in `AddBevel` so the URL is absolute.

```razor title="Pages/PostPage.razor" nocompile
<SocialCardMeta Item="Post" />
```

On a page mapped from an item, you can leave out every parameter. `<SocialCardMeta />` reads `IBevelPageContext.Item`
(the mapped item for item pages, the `BevelPagedResult<T>` slice for paged pages). An item without a card falls back to
`Src`/`DefaultImage`. An explicit `Item`, `Route` or `Src` always wins over the page's item, and `Mapping` still
resolves the ambiguity rule ([[BEVEL109]]).

```razor title="Pages/PostPage.razor" nocompile
<SocialCardMeta />
```

### Preview and export

Open the card under `dotnet watch`, then export to write the PNGs. A second export logs
`Social cards: 0 generated, N skipped`.

```bash title="Terminal"
dotnet watch                       # open /cards/hello-world.png
dotnet run -c Release -- --bevel-build
```

:::

### Per-page overrides from front matter

Let a post author change one card without touching code. Add an optional `Card` property to your post type and return it
from the selector when it is set.

```csharp title="Data/Posts/Post.cs" nocompile
using Bevel.SocialCards;

public sealed record Post(
    string Title,
    string Slug,
    string? Summary = null)
{
    public SocialCardData? Card { get; init; }
}
```

```csharp title="Program.cs" nocompile
post => post.Card ?? new SocialCardData
{
    Title = post.Title,
    Description = post.Summary,
}
```

Set only what you want to change. Everything you leave out comes from the mapping, the site and the built-in values, and
each `layout` member merges on its own.

```yaml title="Data/Posts/launch.md (front matter)"
---

title: Bevel 1.0
card:
    title: Bevel 1.0 is here
    tags: [ release ]
    layout:
        showTags: false
        logoPosition: topRight
---
```

The same shape works in JSON (`"card": { "title": "...", "layout": { "showTags": false } }`). Enum names are
case-insensitive.

> [!NOTE]
> The package never reads `Card` by itself. This is a convention you choose, and the selector is the one place that
> decides what a card shows.

### Hand-made images for some pages

Some pages deserve a designed image. Add an `OgImage` property, return `null` from the selector for those posts so no
card is generated, and pass the image as `Src`.

```csharp title="Program.cs" nocompile
post => post.OgImage is null
    ? new SocialCardData { Title = post.Title }
    : null
```

```razor title="Pages/PostPage.razor" nocompile
<SocialCardMeta Item="Post" Src="@Post.OgImage" />
```

`SocialCardMeta` picks the generated card when the item has one, otherwise `Src`, otherwise `DefaultImage`. Pass `Width`
and `Height` with `Src` when you know them.

### Extra data on your cards

`SocialCardData` has what most cards need. To show more, such as an author and a reading time, inherit it and read the
new fields in a typed template.

```csharp title="Data/Posts/PostCardData.cs" nocompile
using Bevel.SocialCards;

public record PostCardData : SocialCardData
{
    public string? Author { get; init; }
    public int ReadingMinutes { get; init; }
}
```

```razor title="Components/PostCard.razor" nocompile
@inherits SocialCardComponent<PostCardData>

<div class="social-card post-card" dir="@Dir">
    <h1 class="social-card__title">@Card.Title</h1>
    <div class="post-card__byline">
        <span>@Card.Author</span>
        <span>@Card.ReadingMinutes min read</span>
    </div>
</div>
```

```csharp title="Program.cs" nocompile
builder.Services.AddBevelSocialCards(o =>
{
    o.UseTemplate<PostCard>();
    o.Stylesheets.Add("cards/post.css");
});

app.MapSocialCards<Post>(
    "/cards/{Slug}.png",
    (IPosts posts) => posts.Items,
    post => post.Card ?? new PostCardData
    {
        Title = post.Title,
        Author = post.Author.Name,
        ReadingMinutes = post.ReadingMinutes,
    });
```

Authors can set the fields in front matter when the post type uses `public PostCardData? Card`:

```yaml title="Data/Posts/hello.md (front matter)"
---
title: Hello
card:
    author: Khalid Abuhakmeh
    readingMinutes: 6
---
```

<Screenshot Src="/img/social-card-examples/extra-data.png" Alt="A social card with a title and a byline row showing the author and a reading time." Caption="A typed template reading Author and ReadingMinutes from PostCardData." />

- The derived type survives the defaults merge, so `Card.Author` is still there in the template.
- You need no cache setup for the new fields. They change the rendered HTML, and that changes the cache key.
- Return a `PostCardData` wherever the typed template runs. If the data is a plain `SocialCardData`, the render fails
  with [[BEVEL103]] and says which type it expected.
- Use `post.Card` front matter only for types whose properties Bevel can bind: arrays, not `IReadOnlyList<T>`, for
  lists.

## Unique cards for special pages

Most pages share one design. A few deserve their own: the home page, a launch post, a section index. You make them with
a template per mapping, a named template that cards choose, or one shared image for many routes.

### A hero card for the home page

`MapSocialCard` makes one image for one route. Link it from the home page head:

```razor title="Pages/HomePage.razor" nocompile
<SocialCardMeta Route="/cards/home.png" />
```

The template turns off the package CSS with `IncludeBaseStyles`, so its stylesheet is the whole design.

<<< @/eng/SocialCardExamples/Templates/HeroCard.razor title="Components/HeroCard.razor"

A plain stylesheet, not `.razor.css`. It resets the page itself, or the card gets the default 8px body margin and a
scrollbar.

<<< @/eng/SocialCardExamples/wwwroot/cards/hero.css title="wwwroot/cards/hero.css"

Register the stylesheet and map the route. Only this mapping uses `HeroCard`; every other card keeps the site template.

```csharp title="Program.cs" nocompile
using Bevel.SocialCards;

builder.Services.AddBevelSocialCards(o =>
{
    o.Stylesheets.Add("cards/hero.css");
});

app.MapSocialCard("/cards/home.png", _ => new SocialCardData
{
    Title = "Build static sites with ASP.NET Core",
    Description = "Razor components and typed content.",
}).UseTemplate<HeroCard>();
```

<Screenshot Src="/img/social-card-examples/unique-home.png" Alt="A dark blue social card with a small orange site name, a very large white title and a description." Caption="The home page card, drawn by a custom HeroCard template." />

### A named template for one post

Register a template under a name. Any card can pick it with `Template`, from the selector or from front matter. This one
keeps the base styles and adds a badge.

<<< @/eng/SocialCardExamples/Templates/LaunchCard.razor title="Components/LaunchCard.razor"

<<< @/eng/SocialCardExamples/wwwroot/cards/launch.css title="wwwroot/cards/launch.css"

```csharp title="Program.cs" nocompile
builder.Services.AddBevelSocialCards(o =>
{
    o.AddTemplate<LaunchCard>("launch");
    o.Stylesheets.Add("cards/launch.css");
});
```

A post picks it from its front matter:

```yaml title="Data/Posts/bevel-1-0.md (front matter)"
---
title: Bevel 1.0 is here
card:
    template: launch
    layout:
        showTags: false
---
```

<Screenshot Src="/img/social-card-examples/unique-launch.png" Alt="A cream social card with an orange Launch day badge, a large brown title and a description." Caption="A post that sets card.template to launch." />

Names are case-insensitive. A name that is not registered fails the export with [[BEVEL107]], so a typo never falls back
quietly. `default` is reserved for the site template.

A card's `Template` wins over a mapping's `UseTemplate<T>()`. A page can therefore opt out of a hero mapping from its
front matter.

### One shared image for a section

Collection, paged and archive pages are not items, so they have no card of their own. Map one image and point each page
at it with `Route`.

```csharp title="Program.cs" nocompile
app.MapSocialCard("/cards/blog.png", _ => new SocialCardData
{
    Title = "The Bevel blog",
    Description = "Release notes, tutorials and more.",
    Tags = ["news", "tutorials"],
    Layout = new SocialCardLayout { ShowDate = false },
});
```

```razor title="Pages/BlogIndexPage.razor" nocompile
<SocialCardMeta Route="/cards/blog.png" />
```

Use the same tag on every paged and archive page. `Route` applies the path base, writes the width and height, and logs a
warning if no `MapSocialCard` route has that path.

<Screenshot Src="/img/social-card-examples/unique-blog.png" Alt="A social card titled The Bevel blog with a description and two tag chips." Caption="One image shared by the blog index and every paged route." />

Last in line, set a default image. `SocialCardMeta` uses it when a page has no generated card and no `Src`.

```csharp title="Program.cs" nocompile
builder.Services.AddBevelSocialCards(o =>
{
    o.DefaultImage = "img/share.png";
});
```

### What wins when settings overlap

Each member resolves alone. The first level that sets it wins.

| Member               | 1. Card         | 2. Mapping         | 3. Site            | 4. Built-in                |
|----------------------|-----------------|--------------------|--------------------|----------------------------|
| `Template`           | `Template` name | `UseTemplate<T>()` | `UseTemplate<T>()` | `DefaultSocialCard`        |
| `Style`              | `Style`         | `WithStyle`        | `Style`            | minimal-light              |
| `Background`         | `Background`    | `WithBackground`   | `Background`       | the style's own            |
| `SiteName`           | `SiteName`      | `WithDefaults`     | `SiteName`         | none                       |
| `Dir`                | `Dir`           | `WithDefaults`     | `Defaults`         | `auto`                     |
| Each `Layout` member | `Layout`        | `WithDefaults`     | `Defaults.Layout`  | `SocialCardLayout.BuiltIn` |

`WithDefaults` is the mapping's bundle of defaults. An explicit call such as `WithStyle` beats the same member inside
`WithDefaults`.

`Title`, `Description`, `Date` and `Tags` are never defaulted.

Stylesheets add up, they do not replace. Later rules win through the cascade:

| Order | Stylesheets                                          |
|-------|------------------------------------------------------|
| 1     | Package `social-card.css` and the style preset's CSS |
| 2     | Site `Stylesheets`                                   |
| 3     | Mapping `WithStylesheet`                             |
| 4     | Card `Stylesheets`                                   |

A template with `IncludeBaseStyles => false` skips step 1. An explicit `Background` is written after all of them.

