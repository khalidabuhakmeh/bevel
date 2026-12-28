---
title: "Open Graph image size, meta tags, and testing guide"
description: "Use 1200x630 Open Graph images, copy the required Razor meta tags, test previews on localhost, and generate build-time PNG social cards in ASP.NET Core."
seoTitle: "Open Graph Image Size, Tags & Testing Guide | Bevel"
date: 2026-12-28
tags:
  - Open Graph
  - SEO
  - Social Cards
  - ASP.NET Core
---

Use 1200 × 630 pixels (a 1.91:1 aspect ratio) for every Open Graph preview image. That single PNG or JPEG renders cleanly across LinkedIn, X, Slack, Discord, Facebook, and WhatsApp without stretching or awkward cropping. When you keep text inside a safe center zone and emit absolute HTTPS URLs, every shared link displays the full card on the first share.

If you build with ASP.NET Core and Razor, design your card in the [Open Graph image generator](xref:extensions/bevel-socialcards/builder) and export every page's PNG during your .NET build with [Bevel.SocialCards](xref:extensions/bevel-socialcards).

## Recommended Open Graph image size and safe area

Every platform below accepts a 1200 × 630 PNG or JPEG under 5 MB.

| Platform | Recommended size | Aspect ratio | File limit | Notes |
| --- | --- | --- | --- | --- |
| LinkedIn | 1200 × 630 px | 1.91:1 | 5 MB | Slight side crop on narrow feeds |
| X (Twitter) | 1200 × 630 px | 1.91:1 | 5 MB | Use `summary_large_image` |
| Facebook | 1200 × 630 px | 1.91:1 | 8 MB | 600 × 315 px minimum for large cards |
| Slack | 1200 × 630 px | 1.91:1 | 5 MB | Prefers PNG or JPEG over WebP |
| Discord | 1200 × 630 px | 1.91:1 | 8 MB | Uses `og:image` and `theme-color` |
| WhatsApp | 1200 × 630 px | 1.91:1 | 5 MB | Keep total image bytes under 300 KB if possible |

Keep all titles, descriptions, logos, and key graphics inside a 72 px outer safe margin (a 1056 × 486 px inner rectangle). That protects your text if a chat app or mobile feed crops the outer edges.

Right-click the template below to copy it as a transparent 1200 × 630 PNG layer into Photoshop, Figma, Sketch, Affinity, or Photopea, then hide the layer before exporting. You can also download the [transparent PNG](/img/blog/og-safe-area-template-1200x630.png) or [vector SVG](/img/blog/og-safe-area-template-1200x630.svg).

<figure class="shot shot--checker">
  <img src="/img/blog/og-safe-area-template-1200x630.png" width="1200" height="630" alt="Transparent 1200 by 630 pixel Open Graph safe-area template layer with a 72 px outer bleed margin, 1056 by 486 px inner safe area, 630 by 630 px center square crop guide, and center crosshair." />
  <figcaption>Transparent 1200 × 630 Open Graph guide layer. Paste it on top of your canvas, align your text inside the safe area, and hide it before export.</figcaption>
</figure>

Bevel's built-in 1200 × 630 card layout already reserves that exact 72 px safe zone across the title, description, footer, and logo slots. Preview the layout and download your own template in the [Open Graph image generator](xref:extensions/bevel-socialcards/builder).

## Required Open Graph and Twitter meta tags

Link scrapers expect absolute HTTPS URLs in `<head>`. Relative paths like `/cards/post.png` break previews on LinkedIn, X, and Slack.

Here is the complete set of Razor meta tags to render per page:

```razor title="Components/SeoHead.razor"
<meta property="og:site_name" content="Your Site" />
<meta property="og:type" content="article" />
<meta property="og:title" content="@Title" />
<meta property="og:description" content="@Description" />
<meta property="og:url" content="@CanonicalUrl" />
<meta property="og:image" content="@ImageUrl" />
<meta property="og:image:type" content="image/png" />
<meta property="og:image:width" content="1200" />
<meta property="og:image:height" content="630" />
<meta property="og:image:alt" content="@Title" />
<meta name="twitter:card" content="summary_large_image" />
<meta name="twitter:title" content="@Title" />
<meta name="twitter:description" content="@Description" />
<meta name="twitter:image" content="@ImageUrl" />
```

When you use [Bevel.SocialCards](xref:extensions/bevel-socialcards), set `SiteUrl` once and replace the image tags with `<SocialCardMeta />`:

```razor title="Components/SeoHead.razor"
@using Bevel.SocialCards

<meta property="og:site_name" content="Your Site" />
<meta property="og:type" content="article" />
<meta property="og:title" content="@Title" />
<meta property="og:description" content="@Description" />
<meta property="og:url" content="@CanonicalUrl" />
<SocialCardMeta Item="Post" Alt="@Post.Title" />
<meta name="twitter:title" content="@Title" />
<meta name="twitter:description" content="@Description" />
```

`<SocialCardMeta />` emits `og:image`, `og:image:width`, `og:image:height`, `og:image:type`, `og:image:alt`, `twitter:card`, `twitter:image`, and `twitter:image:alt` with the full origin from `BevelOptions.SiteUrl`.

## How to test Open Graph tags on localhost

Social media crawlers cannot reach `http://localhost`, so verify your markup locally first and then test a public URL before sharing.

::: steps

### Inspect your local HTML and PNG route

Start your app with `dotnet watch` and check the rendered `<head>` markup in your browser dev tools. Confirm that `og:image` is an absolute `https://` URL (or points to a valid `/cards/{slug}.png` route in Development) and returns HTTP `200` with `Content-Type: image/png`.

In Bevel, open the **Social cards** badge in the dev toolbar (<xref:help/dev-tools>) to view the card route, dimensions, and rendered PNG right next to your page.

<Screenshot Src="/img/dev-tools/toolbar-social-cards-light.png" Dark="/img/dev-tools/toolbar-social-cards-dark.png" Alt="The Bevel dev toolbar open to the Social cards panel showing a 1200 by 630 preview image, the og:image URL, dimensions, alt text, and route mapping." Caption="The Social cards panel in the Bevel dev toolbar previews the generated PNG and its og:image metadata." />

### Expose your local server over HTTPS for live unfurlers

When you want to check how external crawlers render your card before deploying, expose your local port briefly with a secure tunnel such as Visual Studio Dev Tunnels (`devtunnel host -p 5280 --allow-anonymous`), or push a branch preview URL to your static host. Temporarily point `SiteUrl` at that HTTPS origin while testing.

### Refresh cached previews after edits

LinkedIn, Facebook, and X cache link previews after the first scrape. After changing an image or title on your live site, force a fresh scrape in each platform's validator (LinkedIn Post Inspector, Facebook Sharing Debugger) or append a harmless query string while checking in Slack and Discord.

:::

> [!TIP]
> Set `BevelOptions.SiteUrl` to your real production origin (`https://example.com`) before running a Release export. Without it, Bevel logs a warning and emits relative image URLs that external scrapers skip.

## Generate build-time Open Graph images in ASP.NET Core

Drawing a separate PNG for every post gets tedious fast. With Bevel, one Razor component and a plain stylesheet generate every 1200 × 630 card during `dotnet build`.

::: steps

### Design your card in the browser

Open the [Open Graph image generator](xref:extensions/bevel-socialcards/builder), pick a preset, adjust colors, fonts, and layout switches, and watch the live preview update. The generator runs in your browser and writes the files locally.

<Screenshot Src="/img/blog/og-builder-light.png" Dark="/img/blog/og-builder-dark.png" Alt="The Bevel Open Graph image generator showing a live 1200 by 630 social card preview on the left, the Download all (.zip) button, and preset, color, font, and layout controls on the right." Caption="Design a 1200 × 630 card in the browser generator, adjust presets and layout switches, and export the starter zip." />

### Download the starter zip

Select **Download all (.zip)** to download a zip with `Components/SocialCard.razor`, `wwwroot/cards/social-card.css`, your selected fonts and licenses, and a `README.md` with the exact setup lines.

### Register and map cards in Program.cs

Install `Bevel.SocialCards` and map either a single card route or one card per dataset item:

```bash title="Terminal"
dotnet add package Bevel.SocialCards
```

```csharp title="Program.cs" nocompile
using Bevel.SocialCards;

builder.AddBevel(o => o.SiteUrl = "https://example.com");
builder.Services.AddBevelSocialCards(o =>
{
    o.UseTemplate<SocialCard>();
    o.Stylesheets.Add("cards/social-card.css");
});

var app = builder.Build();

app.MapSocialCards<Post>(
    "/cards/{Slug}.png",
    (ISiteData data) => data.Posts,
    post => new SocialCardData
    {
        Title = post.Title,
        Description = post.Description,
        Date = post.Date,
        Tags = post.Tags,
    });
```

### Export static PNGs with one command

Run your normal static export to render every HTML page and its matching 1200 × 630 PNG card directly from .NET:

```bash title="Terminal"
dotnet run -c Release --no-launch-profile -- --bevel-build dist
```

:::

## Next steps

- Design a custom card in the browser [Open Graph image generator](xref:extensions/bevel-socialcards/builder).
- Read the [Bevel.SocialCards](xref:extensions/bevel-socialcards) docs for custom fonts, caching, and front matter overrides.
- Follow [Technical SEO for Bevel sites](xref:recipes/seo) to combine social cards with canonicals, sitemaps, `robots.txt`, and JSON-LD.
- Read [Why Blazor SEO struggles and how static Razor fixes it](/blog/blazor-seo-static-html-razor-components/) for how pre-rendered HTML helps search and social crawlers.
- Need custom docs, templates, or a static-first migration for your .NET team? See [Bevel services](/services/) or start a thread in [GitHub Discussions](https://github.com/khalidabuhakmeh/bevel/discussions).
