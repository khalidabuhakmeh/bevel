---
title: Bevel.SocialCards
description: Generate a 1200×630 social card (Open Graph image) for every page with the optional Bevel.SocialCards package, from a Razor template and plain CSS.
order: 3
since: "0.6"
---

Bevel.SocialCards renders a social card image for every page. Add the package, then map the cards in `Program.cs`.

```bash title="Terminal"
dotnet add package Bevel.SocialCards
```

```csharp title="Program.cs" nocompile
using Bevel.SocialCards;

builder.Services.AddBevelSocialCards(o => o.SiteName = "My blog");

app.MapSocialCards<Post>(
    "/cards/{Slug}.png",
    (IPosts posts) => posts.Items,
    post => new SocialCardData
    {
        Title = post.Title,
        Description = post.Summary,
        Tags = post.Tags,
    });
```

```razor title="Pages/PostPage.razor" nocompile
<SocialCardMeta Item="Post" />
```

A social card is the picture a chat app or social network shows when someone shares a link. `Bevel.SocialCards` draws
one PNG per page from a Razor component and some CSS. It serves the PNG live under `dotnet watch` and writes it into
your export like any other file. No browser is installed or started: a managed HTML and CSS engine does the drawing.

> [!NOTE]
> **Preview.** The package is young, and its API may change before 1.0. It pins one version of the rendering
> engine, [Meziantou.Framework.WebPlatform.Imaging](https://github.com/meziantou/Meziantou.Framework) `1.0.21`, and the
> engine is not a full browser.
> See [what the engine cannot do](/extensions/bevel-socialcards/design/#what-the-engine-cannot-do).

Pick where to go next:

::: cards

- [Set it up](/extensions/bevel-socialcards/setup/){icon=build} — Install, register, fonts for other scripts and emoji,
  caching and performance.
- [Use it](/extensions/bevel-socialcards/usage/){icon=article} — Map cards, card data, meta tags, and recipes for a blog
  and special pages.
- [Design](/extensions/bevel-socialcards/design/){icon=dashboard_customize} — Templates, seven ready-made styles and
  your own background.
- [Builder](/extensions/bevel-socialcards/builder/){icon=image} — Design a card in your browser and copy the code.
- [Reference](/extensions/bevel-socialcards/reference/){icon=list} — Every option, the BEVEL101 to BEVEL110 codes and
  the cache key.
  :::

## Related

- <xref:reference/templates>
- <xref:recipes/blog>
