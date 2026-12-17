---
title: Set it up
description: Install Bevel.SocialCards, register it, choose options, add fonts for Arabic, Japanese, Chinese and emoji, and tune caching and performance.
order: 1
since: "0.6"
---

Install `Bevel.SocialCards`, register it in `Program.cs`, and configure fonts and caching for your site's social card images.

## Install and register

The package brings about 31 MB of managed engine assemblies. Core Bevel keeps its single dependency.

```bash title="Terminal"
dotnet add package Bevel.SocialCards
```

Register it once, then map one image per item (`MapSocialCards`) or one image for one route (`MapSocialCard`). Every
option has a default, so `AddBevelSocialCards()` alone works.

```csharp title="Program.cs" nocompile
using Bevel.SocialCards;

builder.Services.AddBevelSocialCards();

app.MapSocialCards<Post>(
    "/cards/{Slug}.png",
    (IPosts posts) => posts.Items,
    post => new SocialCardData { Title = post.Title });
```

Each page's head links to its card:

```razor title="Pages/PostPage.razor" nocompile
<SocialCardMeta Item="Post" />
```

Bevel's prebuild does not read `_Imports.razor`, so a data file that mentions `SocialCardData` needs its own `using`:

```csharp title="Data/Posts/Post.cs" nocompile
using Bevel.SocialCards;
```

## Common options

Set options in `AddBevelSocialCards(o => ...)`. Every option has a default. These are the ones most sites touch; the
full list is in [the reference](/extensions/bevel-socialcards/reference/#options).

```csharp nocompile
builder.Services.AddBevelSocialCards(o =>
{
    o.SiteName = "My blog";               // footer text
    o.Style = SocialCardStyles.Blueprint; // a starter look
    o.Background = "cards/background.png";
    o.Stylesheets.Add("cards/social-card.css");
    o.DefaultImage = "img/share.png";     // last-resort og:image
});
```

The package validates options at startup ([[BEVEL101]], [[BEVEL105]]). Looks are covered
in <xref:extensions/bevel-socialcards/design> (or try them in the [builder](/extensions/bevel-socialcards/builder/)),
and mapping in <xref:extensions/bevel-socialcards/usage>.

## Fonts and other scripts

```csharp title="Program.cs" nocompile
builder.Services.AddBevelSocialCards(o =>
{
    o.Fonts.Add(new SocialCardFont(
        "Noto Sans JP",
        "wwwroot/fonts/NotoSansJP.woff2",
        Weight: "400 700"));
    o.Stylesheets.Add("cards/fonts.css");
});
```

```css title="wwwroot/cards/fonts.css"
:root {
    --card-font-family: Inter, "Noto Sans JP", Arimo, sans-serif;
}
```

Bevel.SocialCards bundles Inter, and the engine has fallbacks for Latin, Greek, and Cyrillic. Other scripts need a font
you supply. Register the font once, then add its family name to the card's font stack. The examples below are real
cards drawn by the package.

::: steps

### Register the font

`o.Fonts.Add(new SocialCardFont(family, path, weight))` writes the `@font-face` rule for you. The path is relative to
the content root, for example `wwwroot/fonts/NotoSansJP.woff2`.

### Put it in the font stack

A stylesheet sets `--card-font-family`. Keep `Inter` first so Latin text keeps its look, then your font, then the
fallback.

### Check the result

Open the card route in `dotnet watch`, or export. If a character has no font, [[BEVEL104]] names it.
:::

> [!IMPORTANT]
> **URLs inside a card stylesheet.** Files under `wwwroot` are served to the card renderer at
> `/_card/assets/<path under wwwroot>`. Write `url("/_card/assets/fonts/x.woff2")`. A plain `/fonts/x.woff2` is not
> served: the font silently goes missing and [[BEVEL104]] fires. `o.Fonts` takes care of this for you.

### Arabic (right-to-left)

Set `Dir = "rtl"` on the card. The default `auto` also works for Arabic titles; set it explicitly for mixed or
Latin-first text. The footer and chips mirror. A Latin run such as "ASP.NET Core" keeps its direction inside the
sentence.

```csharp title="Program.cs" nocompile
builder.Services.AddBevelSocialCards(o =>
{
    o.Style = SocialCardStyles.Bevel;
    o.Fonts.Add(new SocialCardFont(
        "Noto Sans Arabic",
        "wwwroot/fonts/NotoSansArabic.woff2",
        Weight: "400 700"));
    o.Stylesheets.Add("fonts/arabic.css");
});

app.MapSocialCard("/cards/arabic.png", _ => new SocialCardData
{
    Title = "كيف تبني موقعاً ثابتاً باستخدام ASP.NET Core",
    Description = "دليل خطوة بخطوة لإنشاء مدونة سريعة.",
    SiteName = "مدونة بيفل",
    Tags = ["ASP.NET Core", "دليل"],
    Dir = "rtl",
});
```

```css title="wwwroot/fonts/arabic.css"
:root {
  --card-font-family: Inter, "Noto Sans Arabic", Arimo, sans-serif;
}
```

<Screenshot Src="/img/social-card-examples/arabic.png" Alt="A social card with an Arabic title, shaped and right to left, and a Latin run inside it." Caption="Arabic with Noto Sans Arabic and Dir = rtl." />

### Japanese

Register Noto Sans JP and add it to the stack. Latin text in the same title still uses Inter.

```csharp title="Program.cs" nocompile
builder.Services.AddBevelSocialCards(o =>
{
    o.Fonts.Add(new SocialCardFont(
        "Noto Sans JP",
        "wwwroot/fonts/NotoSansJP.woff2",
        Weight: "400 700"));
    o.Stylesheets.Add("fonts/japanese.css");
});
```

```css title="wwwroot/fonts/japanese.css"
:root {
    --card-font-family: Inter, "Noto Sans JP", Arimo, sans-serif;
}
```

<Screenshot Src="/img/social-card-examples/japanese.png" Alt="A social card with a Japanese title in kanji and kana and a Latin word." Caption="Japanese with Noto Sans JP." />

### Chinese

Simplified Chinese works the same way with Noto Sans SC.

```csharp title="Program.cs" nocompile
builder.Services.AddBevelSocialCards(o =>
{
    o.Fonts.Add(new SocialCardFont(
        "Noto Sans SC",
        "wwwroot/fonts/NotoSansSC.woff2",
        Weight: "400 700"));
    o.Stylesheets.Add("fonts/chinese.css");
});
```

```css title="wwwroot/fonts/chinese.css"
:root {
    --card-font-family: Inter, "Noto Sans SC", Arimo, sans-serif;
}
```

<Screenshot Src="/img/social-card-examples/chinese.png" Alt="A social card with a Simplified Chinese title and a Latin word." Caption="Simplified Chinese with Noto Sans SC." />

> [!WARNING]
> **Ship the whole font, or your own subset.** The docs' example fonts are tiny subsets that hold only the characters in
> the examples, so other ideographs would show as missing. Noto Sans JP and SC are about 10 and 18 MB as TTF. Get the full
> fonts from [Noto Sans JP](https://github.com/google/fonts/tree/main/ofl/notosansjp)
> and [Noto Sans SC](https://github.com/google/fonts/tree/main/ofl/notosanssc) (SIL Open Font License 1.1), then subset
> them to your site's text if size matters. Keep the original family names when you subset.

### Emoji

Color emoji need a color font. Bevel's examples use Twemoji Mozilla, a COLRv0 font. The engine draws COLRv0. It does not
draw COLRv1 fonts such as Noto Color Emoji's COLRv1 build, so pick a COLRv0 font. The font covers about Emoji 13; newer
emojis show as missing. ZWJ sequences (👩‍💻), flags (🇯🇵) and skin tones (👍🏽) work.

The font goes in a stylesheet, not in `o.Fonts`, because `Fonts` cannot express `unicode-range`. List the emoji font
first and limit it with `unicode-range`. Otherwise Inter's own monochrome heart (U+2764) wins over the color one. Leave
digits, `#` and `*` out of the range, since they are emoji keycap bases.

```css title="wwwroot/cards/emoji.css"
@font-face {
  font-family: "Twemoji Mozilla";
  src: url("/_card/assets/fonts/TwemojiMozilla.woff2")
       format("woff2");
  unicode-range: U+200D, U+FE0F, U+20E3, U+1F1E6-1F1FF,
                 U+1F300-1FAFF, U+2600-27BF, U+2B00-2BFF;
}

:root {
  --card-font-family: "Twemoji Mozilla", Inter, Arimo,
                      sans-serif;
}
```

```csharp title="Program.cs" nocompile
builder.Services.AddBevelSocialCards(o =>
{
    o.Stylesheets.Add("cards/emoji.css");
});
```

<Screenshot Src="/img/social-card-examples/emoji.png" Alt="A social card with a title and description that include color emoji, and emoji in the tag chips." Caption="Color emoji with Twemoji Mozilla." />

Emoji graphics: [Twemoji](https://github.com/twitter/twemoji) by Twitter, Inc. and other contributors,
licensed [CC-BY 4.0](https://creativecommons.org/licenses/by/4.0/) (the Twemoji Mozilla font build is Apache-2.0).
See [THIRD-PARTY-NOTICES.md](https://github.com/khalidabuhakmeh/bevel/blob/main/THIRD-PARTY-NOTICES.md).

### When a font is missing

Here is the Japanese card with no CJK font registered:

<Screenshot Src="/img/social-card-examples/missing-glyphs.png" Alt="A social card where the Latin words are readable and every Japanese character is replaced by a black box labeled NO GLYPH." Caption="No CJK font: every Japanese character becomes a NO GLYPH box." />

The Latin text is fine. Every character no font covers draws as a box instead of a letter. At export Bevel logs one
warning per card (wrapped here to fit; the real line ends with a link to the [[BEVEL104]] page):

```text
warning BEVEL104: Social card /cards/missing-glyphs.png contains
characters no font covers: U+3067 (で), U+9759 (静), U+7684 (的),
U+30B5 (サ), U+30A4 (イ), U+30C8 (ト), U+3092 (を), U+4F5C (作),
U+308B (る), U+30B3 (コ) (+29 more). They render as empty boxes;
add a font that covers them to Fonts. Help: <link to BEVEL104>
```

Add a font that covers the characters, as in the Japanese example. To stop the build instead of warning, turn the
warning into an error ([[BEVEL104]]):

```csharp title="Program.cs" nocompile
builder.Services.AddBevelSocialCards(o =>
{
    o.FailOnMissingGlyphs = true;
});
```

What the check does and does not do:

- It checks coverage against your `Fonts`, the bundled fonts, `@font-face` rules in your stylesheets and their
  `unicode-range`.
- It does not check shaping. Ligatures and joining are the engine's job, so look at the image.
- Latin, Greek and Cyrillic are always covered by the engine's fallback.
- Variation selectors and joiners do not trigger false warnings.

## Caching and performance

Cards are the slowest part of an export, so Bevel caches them. The notes below cover the cache, how dev and export
differ, and what to watch on a large site.

### Caching

Bevel keeps a content-addressed cache in `obj/bevel/social-card-cache` (change it with `CachePath`; relative paths start
at the content root). A stored image is reused when nothing it depends on has
changed. The [cache key](/extensions/bevel-socialcards/reference/#cache-key) covers everything the image depends on.

Edit a font, a background, or the template, and only the affected cards render again. Delete the folder at any time; Bevel
rebuilds it. An unreadable cache never fails a build ([[BEVEL106]]).

```csharp title="Program.cs" nocompile
builder.Services.AddBevelSocialCards(o =>
{
    o.CachePath = "obj/bevel/social-card-cache";
    o.CacheEnabled = false; // turn the cache off
});
```

Bevel removes unused images after an export. A second export logs `Social cards: 0 generated, N skipped`.

### Dev and export

Under `dotnet watch`, each card route answers live. The response carries an `ETag` and `Cache-Control: no-cache`, so a
repeat request with `If-None-Match` gets `304`. Change a font or a background and the next request regenerates the
image; hot-reloaded Razor changes alter the HTML and miss the cache the same way.

In an export, cards are ordinary static routes. They appear in the export manifest, are deduplicated by hash and are
committed atomically with the rest of the site. A card that fails to render fails the export and names the route
([[BEVEL103]]).

### Speed and memory

The engine renders each card in a fresh context, which keeps memory flat. Expect about 150 MB for the engine plus about
30 MB per card drawn at once. `MaxParallelism` caps that. The default is `min(4, number of cores)`. Lower it
on a small CI runner; raise it only if you have memory to spare. Cached cards cost almost nothing.

```csharp title="Program.cs" nocompile
builder.Services.AddBevelSocialCards(o =>
{
    o.MaxParallelism = 2;
});
```

### Package size

The package brings about 31 MB of managed engine assemblies; core Bevel keeps its single dependency. The engine needs
about 150 MB of memory plus about 30 MB per card drawn at once.
