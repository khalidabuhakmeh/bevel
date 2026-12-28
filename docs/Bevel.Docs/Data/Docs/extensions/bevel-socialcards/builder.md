---
title: Open Graph image generator
seoTitle: "Free Open Graph & OG Image Generator for Razor | Bevel"
description: Design a 1200x630 Open Graph social card in your browser with no sign-up or watermark, then download the Razor template, CSS, fonts, and Program.cs.
order: 4
layout: tool
since: "0.6"
label: Tool
labelTone: neutral
---

Design a 1200 by 630 Open Graph preview card in your browser with no sign-up or watermark. Download one zip with your
Razor template, CSS, fonts, and `Program.cs` setup code.

Built for .NET teams who want repeatable build-time social cards. Nothing is uploaded, and you own the generated Razor
template and stylesheet.

<SocialCardBuilder />

## About the builder

Pick a style, change colors, fonts, and layout, and watch the card update. The builder writes the template, the
stylesheet, the font registration and the `Program.cs` lines for you. The builder runs in your browser, makes no network calls
beyond loading its own preview and font files from this site, and never uploads a background image you choose. Options and setup details are in <xref:extensions/bevel-socialcards> and <xref:extensions/bevel-socialcards/usage>.

## How to use the result

The builder gives you a zip, not a hosted service. Three steps put its output into your site.

::: steps

### Download the bundle

Choose **Download all (.zip)** above the settings. The zip holds a `social-card/` folder laid out like a Bevel project:
the Razor template, the stylesheet, your uploaded background and the font files and licenses of the font you picked,
plus a `README.md` with the steps, every code snippet and a link that reopens your design. The archive is built in your browser,
and nothing is uploaded. Copy the folder's contents into your project.

```tree
social-card/
├── README.md
├── Components/SocialCard.razor
├── licenses/ # font licenses (if font picked)
└── wwwroot/
    ├── cards/
    │   ├── social-card.css
    │   └── background.png # optional background
    └── fonts/ # font files (if font picked)
```

Prefer pieces? Each tab under **Your code** has its own Copy and Download buttons. Copy a font file to the exact path
the Fonts tab shows, because the `@font-face` `url()` points there. A custom font is the exception: the builder only
knows its name, so the zip cannot hold the file and you copy it yourself.

### Register the card

Paste the `Program.cs` lines into your app. Use the single-page mapping for one card, or the collection mapping for one
card per item.

```csharp title="Program.cs" nocompile
using Bevel.SocialCards;

builder.Services.AddBevelSocialCards(o =>
{
    o.UseTemplate<SocialCard>();
    o.Stylesheets.Add("cards/social-card.css");
});

// One card for one route:
app.MapSocialCard("/cards/home.png", _ => new SocialCardData
{
    Title = "My site",
});

// Or one card per item:
app.MapSocialCards<Post>(
    "/cards/{Slug}.png",
    (IPosts posts) => posts.Items,
    post => new SocialCardData { Title = post.Title });
```

### Share the design

The address bar holds your settings, so you can bookmark or send the link. An uploaded background is not part of it.
:::

<<< @/docs/Bevel.Docs/Snippets/social-cards.md#plain-css render

> [!NOTE]
> **The preview is your browser, not Bevel.** Bevel draws cards with a managed engine, not a browser. The builder only
> changes CSS variables and layout switches the engine supports, but always check the real PNG from your own site. Sizes:
> 1200 by 630.

The `card:` front matter output is for the per-page overrides recipe in <xref:extensions/bevel-socialcards/usage#per-page-overrides-from-front-matter>. It only works if your page model has a `Card` property filled from front matter:

```yaml title="Data/Posts/launch.md (front matter)"
---
title: Bevel 1.0
card:
    title: Bevel 1.0 is here
    layout:
        showTags: false
---
```

## Related

- <xref:extensions/bevel-socialcards/setup>
- <xref:extensions/bevel-socialcards/usage>
- <xref:extensions/bevel-socialcards/design>
- <xref:extensions/bevel-socialcards/reference>
- [Open Graph image size, meta tags, and testing guide](/blog/open-graph-image-size-and-testing-guide/)
