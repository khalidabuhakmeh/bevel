---
title: Reference
seoTitle: "Bevel.SocialCards options and diagnostics"
description: Every Bevel.SocialCards option, the BEVEL101 to BEVEL110 diagnostic codes, and how the cache key is made.
order: 5
since: "0.6"
---

Look up every `Bevel.SocialCards` option, diagnostic code ([[BEVEL101]] to [[BEVEL110]]), and cache key input in one place.

## Options

Set these in `AddBevelSocialCards(o => ...)`. The package validates them at startup ([[BEVEL101]], [[BEVEL105]]).

| Option                                    | Default                       | What it does                                                                                                          |
|-------------------------------------------|-------------------------------|-----------------------------------------------------------------------------------------------------------------------|
| `Width`, `Height`                         | `1200`, `630`                 | Image size in pixels.                                                                                                 |
| `Style`                                   | none                          | A style preset, for example `SocialCardStyles.Bevel`.                                                                 |
| `Background`                              | none                          | Site-wide background image path.                                                                                      |
| `Fonts`                                   | empty                         | `SocialCardFont(Family, Path, Weight?, Style?)` entries, each emitted as an `@font-face`. Added to the bundled Inter. |
| `Stylesheets`                             | empty                         | Site-wide plain CSS files, appended after the package CSS.                                                            |
| `SiteName`                                | none                          | Footer text.                                                                                                          |
| `Defaults`                                | empty `SocialCardData`        | Site-wide defaults, including `Layout`.                                                                               |
| `UseTemplate<T>()`                        | built-in card                 | The site template.                                                                                                    |
| `AddTemplate<T>(name)`                    | none                          | A named template for `SocialCardData.Template`.                                                                       |
| `DefaultImage`                            | none                          | Last-resort image for `<SocialCardMeta />`: a path or an absolute URL.                                                |
| `DefaultImageWidth`, `DefaultImageHeight` | none                          | Its size, when known.                                                                                                 |
| `MaxParallelism`                          | `min(4, cores)`               | Cards drawn at the same time.                                                                                         |
| `CachePath`                               | `obj/bevel/social-card-cache` | Cache folder, relative to the content root.                                                                           |
| `CacheEnabled`                            | `true`                        | Use the persistent cache.                                                                                             |
| `FailOnMissingGlyphs`                     | `false`                       | Turn [[BEVEL104]] into an error.                                                                                      |

Every option in one place, with its default:

```csharp title="Program.cs" nocompile
builder.Services.AddBevelSocialCards(o =>
{
    o.Width = 1200;
    o.Height = 630;
    o.Style = SocialCardStyles.Bevel;
    o.Background = "cards/background.png";
    o.Fonts.Add(new SocialCardFont(
        "Noto Sans JP", "wwwroot/fonts/NotoSansJP.woff2"));
    o.Stylesheets.Add("cards/social-card.css");
    o.SiteName = "My blog";
    o.Defaults = new SocialCardData { Dir = "auto" };
    o.UseTemplate<SocialCard>();
    o.AddTemplate<LaunchCard>("launch");
    o.DefaultImage = "img/share.png";
    o.DefaultImageWidth = 1200;
    o.DefaultImageHeight = 630;
    o.MaxParallelism = 4;
    o.CachePath = "obj/bevel/social-card-cache";
    o.CacheEnabled = true;
    o.FailOnMissingGlyphs = false;
});
```

Starter presets live on `SocialCardStyles`: `MinimalLight` (the default), `MinimalDark`, `Gradient`, `Mesh`,
`Blueprint`, `Geometric` and `Bevel`. `Gradient` needs no image.

## Messages and codes

| Code         | Meaning                                                                                         |
|--------------|-------------------------------------------------------------------------------------------------|
| [[BEVEL101]] | A font, background or stylesheet file was not found.                                            |
| [[BEVEL102]] | A card asked for an asset that could not be loaded.                                             |
| [[BEVEL103]] | A card failed to render, or its title is blank.                                                 |
| [[BEVEL104]] | Characters in the card have no font.                                                            |
| [[BEVEL105]] | Invalid options, or a reserved or duplicate template name.                                      |
| [[BEVEL106]] | The cache could not be used.                                                                    |
| [[BEVEL107]] | A card named a template that is not registered.                                                 |
| [[BEVEL108]] | The engine dropped part of a stylesheet.                                                        |
| [[BEVEL109]] | An item has more than one mapping and no name was given.                                        |
| [[BEVEL110]] | A card's `Background` or `Stylesheets` path is not allowed, or a stylesheet contains `</style`. |

### Where asset paths resolve

- **Paths from code** (`o.Background`, `o.Stylesheets`, `WithBackground`, `WithStylesheet`, `WithDefaults`) resolve in `wwwroot` first, then the content root.
- **Paths from card data** (selector or front matter) resolve in `wwwroot` only and must use letters, digits, `- _ . / @`, or spaces. Disallowed characters (`..`, leading `/`, drive letters, schemes, quotes, parentheses, backslashes, markup) fail with [[BEVEL110]].
- **Symbolic links** in `wwwroot` pointing outside it are ignored. Any stylesheet containing `</style` fails with [[BEVEL110]].
- **Keep data-selected stylesheets self-contained:** avoid `url("/_card/assets/...")` references inside stylesheets chosen from front matter, since those can reach content-root assets configured in code.

Each image logs a Debug line (`generated` or `skipped (cache)`). An export ends with an Information line such as `Social cards: 3 generated, 141 skipped`.

## Cache key

The persistent cache is explained in <xref:extensions/bevel-socialcards/setup#caching-and-performance>. The key mixes:

- the rendered HTML (so any change to your data or template misses);
- the engine and package version and the image size;
- the template type and style name;
- the name and SHA-256 of every file the card loaded (fonts, backgrounds, logos, CSS images), including files it asked
  for and could not find.

## Related

- <xref:extensions/bevel-socialcards/setup>
- <xref:extensions/bevel-socialcards/usage>
- <xref:extensions/bevel-socialcards/design>
- <xref:reference/diagnostics>
