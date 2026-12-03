---
title: Builder
description: Design a Bevel.SocialCards card in your browser, then copy the Razor template, CSS, fonts and Program.cs it produces. Nothing leaves your machine.
order: 4
layout: tool
since: "0.6"
---

<SocialCardBuilder />

## About the builder

Pick a style, change colors, fonts and layout, and watch the card update. The builder writes the template, the stylesheet, the font registration and the `Program.cs` lines for you. It runs in your browser, makes no network calls, and never uploads a background image you choose. Setup and options are in [Bevel.SocialCards](/extensions/bevel-socialcards/) and [Use it](/extensions/bevel-socialcards/usage/).

## How to use the result

::: steps
### Copy the files
Save each file where the layout below shows. The font and background only exist if you picked them. For a font, copy the file or files to the exact path the Fonts tab shows (the tab's note lists it, for example `wwwroot/fonts/…`), because the `@font-face` `url()` points there.

```text
MyApp/
├── Components/SocialCard.razor
└── wwwroot/
    ├── cards/
    │   ├── social-card.css
    │   └── background.png     (your own background)
    └── fonts/
        └── Inter.woff2        (the font file you picked; take the name from the Fonts tab)
```

### Register the card
Paste the `Program.cs` lines into your app. Use the single-page mapping for one card, or the collection mapping for one card per item.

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
> **The preview is your browser, not Bevel.** Bevel draws cards with a managed engine, not a browser. The builder only changes CSS variables and layout switches the engine supports, but always check the real PNG from your own site. Sizes: 1200 by 630.

The `card:` front matter output is for the per-page overrides recipe in [Use it](/extensions/bevel-socialcards/usage/#per-page-overrides-from-front-matter). It only works if your page model has a `Card` property filled from front matter:

```yaml title="Data/Posts/launch.md (front matter)"
---
title: Bevel 1.0
card:
  title: Bevel 1.0 is here
  layout:
    showTags: false
---
```
