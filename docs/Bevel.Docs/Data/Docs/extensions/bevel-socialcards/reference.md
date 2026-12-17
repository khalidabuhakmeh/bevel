---
title: Reference
description: Every Bevel.SocialCards option, the BEVEL101 to BEVEL110 diagnostic codes, and how the cache key is made.
order: 5
since: "0.6"
---

Look up every `Bevel.SocialCards` option, diagnostic code (`BEVEL101` to `BEVEL110`), and cache key input in one place.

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

Paths from code (`o.Background`, `o.Stylesheets`, `WithBackground`, `WithStylesheet`, `WithDefaults`) look in `wwwroot`
first, then the content root. Paths from card data (the `Background` and `Stylesheets` your selector or front matter
returns) are untrusted and resolve in `wwwroot` only. They must be relative and use letters, digits and `- _ . / @` or a
space. Anything else (`..`, a leading `/`, a drive letter, a scheme such as `https:`, quotes, parentheses, backslashes,
markup) fails with [[BEVEL110]]. Symbolic links in `wwwroot` that point outside it are ignored. A stylesheet that
contains `</style` is rejected with [[BEVEL110]].

A stylesheet chosen by card data must live in `wwwroot`. A `url()` inside it that points to `/_card/assets/...` can
still reach content-root files through the fallbacks you configured in code. Keep stylesheets that cards can select free
of such references. This is a known limitation, and we plan tighter rules.

Each image logs a Debug line (`generated` or `skipped (cache)`). An export ends with an Information line such as
`Social cards: 3 generated, 141 skipped`.

## Cache key

The persistent cache is explained in <xref:extensions/bevel-socialcards/setup#caching-and-performance>. The key mixes:

- the rendered HTML (so any change to your data or template misses);
- the engine and package version and the image size;
- the template type and style name;
- the name and SHA-256 of every file the card loaded (fonts, backgrounds, logos, CSS images), including files it asked
  for and could not find.
