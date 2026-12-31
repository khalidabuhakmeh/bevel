---
title: "Make 2027 the Year of Small, Personal Static Sites"
description: "Build personal, weird, and community websites in 2027. Explore 14 C# static site generator examples with screenshots, from blogs and podcasts to shops."
seoTitle: "14 Static Site Examples to Build in 2027 with Bevel"
date: 2026-12-31
tags:
  - Showcase
  - Samples
  - ASP.NET Core
  - Static Sites
---

I love static sites because of what they give back to people. When you peel away the dashboards, login walls, and endless update nags, a website goes back to being something you made with your own hands to share with someone else. It can be a quiet journal, a goofy side project, a home for your band, a weekend wedding guide, or a neighborhood swap board that helps your street.

Too much of the web got flattened into the same five feeds and subscription templates. I want people building small, beautiful, slightly weird corners of the internet again, and keeping them online without turning a passion project into a second job. Your words and photos sit in plain files you own, you can publish them anywhere (including free options in [how to host a static website for free](/blog/how-to-host-a-static-website-for-free/), like [GitHub Pages](xref:deploy/github-pages)), and they stay online for years.

To help you picture what you might build next, Bevel includes 14 complete sample sites. Browse the full gallery on [Samples](xref:community/samples) or explore the source under [`samples/`](https://github.com/khalidabuhakmeh/bevel/tree/main/samples). Every one runs on ASP.NET Core, Razor, and .NET 10, so if you already love C#, Bevel gives you a C# static site generator that feels familiar on day one.

Every sample is built to be read in five minutes and made your own in an afternoon. Open `Program.cs` to see every page and route in one place, swap in your own Markdown, YAML, CSV, or TOML files under `Data/`, or edit text right in the browser with [Bevel.Editor](xref:extensions/bevel-editor) as a local Git-based CMS. Pages, responsive images, social cards, and downloadable calendar or contact files all come wired up and update together as you work.

## Writing, teaching, and selling on your own terms

These four samples come with step-by-step guides in the docs and cover the everyday ways people share ideas, run events, and sell what they make.

### Your Next Technical Blog

::: tabs
### Light

<Screenshot Src="/img/samples/blog-hero-light.png" Alt="The Bevel Dispatch sample blog homepage showing navigation, featured post cards, and editorial typography. (light theme)" Caption="The Bevel Dispatch: your essays, drafts, and release notes in plain Markdown." />

### Dark

<Screenshot Src="/img/samples/blog-hero-dark.png" Alt="The Bevel Dispatch sample blog homepage showing navigation, featured post cards, and editorial typography. (dark theme)" Caption="The Bevel Dispatch: your essays, drafts, and release notes in plain Markdown." />
:::

A blog should feel like yours, a place where your notes, essays, and weird little experiments live without an algorithm deciding who sees them. This sample pairs calm reading typography with Markdown writing, tags, categories, archives, RSS, and a built-in static site search, making it a strong starting point if you are looking for the best static site generator for a blog in .NET. You can even keep a live endpoint running beside your static pages whenever you want one.

Explore [`samples/Bevel.SampleBlog`](https://github.com/khalidabuhakmeh/bevel/tree/main/samples/Bevel.SampleBlog) or follow [Build a blog](xref:recipes/blog).

### Your Next Conference Website

::: tabs
### Light

<Screenshot Src="/img/tutorial/home-final-light.png" Alt="Bevel Conf 2027 conference homepage showing the event hero, venue details, and navigation links. (light theme)" Caption="Bevel Conf 2027: schedules, speakers, and a one-click calendar file for attendees." />

### Dark

<Screenshot Src="/img/tutorial/home-final-dark.png" Alt="Bevel Conf 2027 conference homepage showing the event hero, venue details, and navigation links. (dark theme)" Caption="Bevel Conf 2027: schedules, speakers, and a one-click calendar file for attendees." />
:::

Community events run on excitement and clear details. People want to know who is speaking, which room to walk into, and how to drop the schedule onto their phone. This finished tutorial site brings speakers, sessions, sponsors, venue info, and a downloadable calendar file together in one calm place that volunteers can update by editing plain text files.

Explore [`samples/Bevel.Conference`](https://github.com/khalidabuhakmeh/bevel/tree/main/samples/Bevel.Conference) or walk through the [Conference tutorial](xref:get-started/tutorial).

### Your Next Small Online Shop

::: tabs
### Light

<Screenshot Src="/img/samples/ecommerce-hero-light.png" Alt="Bevel and Bottle online shop homepage featuring editorial product photography and category navigation. (light theme)" Caption="Bevel and Bottle: a warm, fast storefront built around six fictional products." />

### Dark

<Screenshot Src="/img/samples/ecommerce-hero-dark.png" Alt="Bevel and Bottle online shop homepage featuring editorial product photography and category navigation. (dark theme)" Caption="Bevel and Bottle: a warm, fast storefront built around six fictional products." />
:::

Not every shop needs a sprawling storefront platform taking a cut of your sanity. Small makers, coffee roasters, and indie creators often need a handful of honest product pages, crisp photography, a working cart, and fast browsing. This Jamstack ecommerce sample shows how warm and inviting a small catalog can feel when every product lives in a single Markdown file.

Explore [`samples/Bevel.Ecommerce`](https://github.com/khalidabuhakmeh/bevel/tree/main/samples/Bevel.Ecommerce) or read [Build a product catalog](xref:recipes/ecommerce).

### Your Next OpenAPI Documentation Site

::: tabs
### Light

<Screenshot Src="/img/recipes/openapi-docs-light.png" Alt="Petstore OpenAPI reference documentation site showing endpoint groups, sidebar navigation, and version pills. (light theme)" Caption="Petstore API Reference: readable REST docs generated straight from openapi.json." />

### Dark

<Screenshot Src="/img/recipes/openapi-docs-dark.png" Alt="Petstore OpenAPI reference documentation site showing endpoint groups, sidebar navigation, and version pills. (dark theme)" Caption="Petstore API Reference: readable REST docs generated straight from openapi.json." />
:::

Good documentation is an act of kindness toward the people using what you built. This sample turns an OpenAPI spec into readable, browseable reference pages organized by endpoint group, so developers can find what they need and download the raw spec without waiting on a slow viewer. If you want a .NET documentation generator that stays inside your existing project, start here.

Explore [`samples/Bevel.OpenApiDocs`](https://github.com/khalidabuhakmeh/bevel/tree/main/samples/Bevel.OpenApiDocs) or follow [Generate static REST API docs from OpenAPI](xref:recipes/openapi-docs).

## Personal corners of the web

These four samples are for putting your own voice, work, and creative life online without renting space on someone else's social network.

### Your Next Developer Resume and Portfolio

::: tabs
### Light

<Screenshot Src="/img/samples/resume-home-light.png" Alt="Megan Liu personal resume and engineering portfolio homepage with profile summary and clean Swiss typography. (light theme)" Caption="Megan Liu: a calm home for your story, work history, and contact card." />

### Dark

<Screenshot Src="/img/samples/resume-home-dark.png" Alt="Megan Liu personal resume and engineering portfolio homepage with profile summary and clean Swiss typography. (dark theme)" Caption="Megan Liu: a calm home for your story, work history, and contact card." />
:::

Your career deserves more than a locked PDF and a social profile full of ads. This personal monograph puts your story, case studies, skills, and endorsements on a page you control, while also offering a clean printable CV and a downloadable vCard so people can save your contact info right from the footer.

Explore [`samples/Bevel.Resume`](https://github.com/khalidabuhakmeh/bevel/tree/main/samples/Bevel.Resume).

### Your Next Podcast Website

::: tabs
### Light

<Screenshot Src="/img/samples/podcast-home-light.png" Alt="The Facet Frequency podcast homepage with cover artwork, latest episode preview, and guest links. (light theme)" Caption="The Facet Frequency: episodes, transcripts, guests, and feeds under your own roof." />

### Dark

<Screenshot Src="/img/samples/podcast-home-dark.png" Alt="The Facet Frequency podcast homepage with cover artwork, latest episode preview, and guest links. (dark theme)" Caption="The Facet Frequency: episodes, transcripts, guests, and feeds under your own roof." />
:::

Podcasts thrive when listeners have a reliable place to wander back through old conversations, skim transcripts, and subscribe however they like. This sample pairs episode pages, guest bios, chapter markers, and a friendly audio player with [Pagefind search](xref:extensions/bevel-pagefind) and feeds for every major app.

Explore [`samples/Bevel.Podcast`](https://github.com/khalidabuhakmeh/bevel/tree/main/samples/Bevel.Podcast).

### Your Next Art or Craft Portfolio

::: tabs
### Light

<Screenshot Src="/img/samples/portfolio-home-light.png" Alt="Sora Takahashi Ceramic Studio portfolio homepage displaying museum ceramic photography and artist statement. (light theme)" Caption="Sora Takahashi Ceramic Studio: let the work speak first." />

### Dark

<Screenshot Src="/img/samples/portfolio-home-dark.png" Alt="Sora Takahashi Ceramic Studio portfolio homepage displaying museum ceramic photography and artist statement. (dark theme)" Caption="Sora Takahashi Ceramic Studio: let the work speak first." />
:::

Visual work needs room to breathe. Whether you make ceramics, take street photos, bind books, or paint watercolors, this gallery-style portfolio keeps the focus on your pieces, exhibition history, and studio notes, with a quiet lightbox for closer looks.

Explore [`samples/Bevel.Portfolio`](https://github.com/khalidabuhakmeh/bevel/tree/main/samples/Bevel.Portfolio).

### Your Next Band or Music Website

::: tabs
### Light

<Screenshot Src="/img/samples/band-home-light.png" Alt="GLASS HARBOR band website homepage with live performance photography, release highlights, and tour links. (light theme)" Caption="GLASS HARBOR: music, press kit, and tour dates your fans can bookmark." />

### Dark

<Screenshot Src="/img/samples/band-home-dark.png" Alt="GLASS HARBOR band website homepage with live performance photography, release highlights, and tour links. (dark theme)" Caption="GLASS HARBOR: music, press kit, and tour dates your fans can bookmark." />
:::

Fans should be able to hear your songs and check your next show without downloading another app or fighting a feed. This dark-first band site puts your discography, track previews, press quotes, and tour calendar in one loud, memorable spot, complete with a downloadable `.ics` file of upcoming dates.

Explore [`samples/Bevel.Band`](https://github.com/khalidabuhakmeh/bevel/tree/main/samples/Bevel.Band).

## Communities, causes, and shared moments

Some of the best websites on earth serve a few hundred people who care about the same wedding weekend, watershed, indie tool, or neighborhood.

### Your Next Wedding or Event Website

::: tabs
### Light

<Screenshot Src="/img/samples/announcement-home-light.png" Alt="Clara and Mateo wedding announcement homepage featuring conservatory photography and weekend schedule details. (light theme)" Caption="Clara and Mateo: a keepsake invitation you can keep online long after the cake is gone." />

### Dark

<Screenshot Src="/img/samples/announcement-home-dark.png" Alt="Clara and Mateo wedding announcement homepage featuring conservatory photography and weekend schedule details. (dark theme)" Caption="Clara and Mateo: a keepsake invitation you can keep online long after the cake is gone." />
:::

Planning a wedding or family reunion means answering the same travel, hotel, and dress-code questions ten times a day. This warm invitation site gathers the weekend timeline, your story, lodging blocks, an FAQ, and a calendar invite guests can save in one tap, with zero ads or tracking scripts following your loved ones around.

Explore [`samples/Bevel.Announcement`](https://github.com/khalidabuhakmeh/bevel/tree/main/samples/Bevel.Announcement).

### Your Next Static Landing Page

::: tabs
### Light

<Screenshot Src="/img/samples/marketing-home-light.png" Alt="Plumb product marketing homepage with headline, install command bar, and product metrics. (light theme)" Caption="Plumb: a focused landing page and changelog for something you built." />

### Dark

<Screenshot Src="/img/samples/marketing-home-dark.png" Alt="Plumb product marketing homepage with headline, install command bar, and product metrics. (dark theme)" Caption="Plumb: a focused landing page and changelog for something you built." />
:::

When you launch a small tool, a newsletter, or a local shop, you want a fast static landing page that explains what you made and lets people try it. This static website for business and indie software teams puts your pitch, install command, benchmarks, pricing, and changelog front and center, paired with tailored share previews powered by the [Open Graph and OG image generator](xref:extensions/bevel-socialcards/builder) (see our [Open Graph image size and testing guide](/blog/open-graph-image-size-and-testing-guide/) for platform crop rules).

Explore [`samples/Bevel.Marketing`](https://github.com/khalidabuhakmeh/bevel/tree/main/samples/Bevel.Marketing).

### Your Next Nonprofit or Charity Website

::: tabs
### Light

<Screenshot Src="/img/samples/charity-home-light.png" Alt="Cascadia Watershed Trust nonprofit homepage with river photography, mission statement, and program highlights. (light theme)" Caption="Cascadia Watershed Trust: clear impact numbers and upcoming volunteer days." />

### Dark

<Screenshot Src="/img/samples/charity-home-dark.png" Alt="Cascadia Watershed Trust nonprofit homepage with river photography, mission statement, and program highlights. (dark theme)" Caption="Cascadia Watershed Trust: clear impact numbers and upcoming volunteer days." />
:::

Trust grows when people can clearly see where their time and donations go. This sample gives a local watershed charity a welcoming home for restoration stories, five-year spending transparency, downloadable annual report CSV data, and volunteer work-party invites neighbors can add straight to their calendars.

Explore [`samples/Bevel.Charity`](https://github.com/khalidabuhakmeh/bevel/tree/main/samples/Bevel.Charity).

### Your Next Community Fundraiser Page

::: tabs
### Light

<Screenshot Src="/img/samples/fundraiser-home-light.png" Alt="Alder and Iron Community Woodshop fundraiser homepage with workshop photo and funding progress meter. (light theme)" Caption="Alder and Iron: bring a neighborhood project to life with updates people want to share." />

### Dark

<Screenshot Src="/img/samples/fundraiser-home-dark.png" Alt="Alder and Iron Community Woodshop fundraiser homepage with workshop photo and funding progress meter. (dark theme)" Caption="Alder and Iron: bring a neighborhood project to life with updates people want to share." />
:::

Rallying friends and neighbors around a shared space, like a community woodshop or school library, works best when updates are easy to share. This campaign page keeps your goal, reward tiers, budget breakdown, and backer updates front and center, and its social card generator draws live funding progress right onto share images for strong static site SEO and social previews.

Explore [`samples/Bevel.Fundraiser`](https://github.com/khalidabuhakmeh/bevel/tree/main/samples/Bevel.Fundraiser).

### Your Next Local Showroom or Inventory Site

::: tabs
### Light

<Screenshot Src="/img/samples/dealer-home-light.png" Alt="Bevel Motors classic car showroom homepage featuring vehicle photography, decade chips, and price links. (light theme)" Caption="Bevel Motors: a browseable catalog built for enthusiasts who love the details." />

### Dark

<Screenshot Src="/img/samples/dealer-home-dark.png" Alt="Bevel Motors classic car showroom homepage featuring vehicle photography, decade chips, and price links. (dark theme)" Caption="Bevel Motors: a browseable catalog built for enthusiasts who love the details." />
:::

Independent bike shops, bookstores, watchmakers, and classic car dealers have deep stories behind every item they carry. This showroom sample turns an inventory spreadsheet and Markdown write-ups into a joyful place to browse, filter, compare two favorites side by side, and search fast with static site search.

Explore [`samples/Bevel.Dealer`](https://github.com/khalidabuhakmeh/bevel/tree/main/samples/Bevel.Dealer).

### Your Next Neighborhood Classifieds Board

::: tabs
### Light

<Screenshot Src="/img/samples/classifieds-home-light.png" Alt="Neighborhood Exchange classifieds board homepage with local categories, listings grid, and search trigger. (light theme)" Caption="Neighborhood Exchange: a friendly community board free from feed clutter." />

### Dark

<Screenshot Src="/img/samples/classifieds-home-dark.png" Alt="Neighborhood Exchange classifieds board homepage with local categories, listings grid, and search trigger. (dark theme)" Caption="Neighborhood Exchange: a friendly community board free from feed clutter." />
:::

Local buy-nothing and swap boards do real good, yet most of them live inside noisy social apps that bury posts you wanted to see. This neighborhood board gives neighbors a calm place to browse bikes, tools, and free household finds by category, price, or neighborhood, search locally, and save items to a private browser watchlist.

Explore [`samples/Bevel.Classifieds`](https://github.com/khalidabuhakmeh/bevel/tree/main/samples/Bevel.Classifieds).

## Pick one and build something yours

Clone the repo, run whichever sample feels closest to the thing rattling around in your head, and start swapping in your own words and photos:

```bash title="Terminal"
dotnet run --project samples/Bevel.Podcast
```

When you are ready to publish, follow the [Bevel quickstart](xref:get-started/quickstart) or pick a host from [how to host a static website for free](/blog/how-to-host-a-static-website-for-free/). If your team wants help building or migrating a .NET static site, check out [Bevel services](/services/). Pick one small idea, make it a little weird, and put it on the web in 2027.
