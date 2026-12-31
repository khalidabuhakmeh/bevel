---
title: Sample sites
seoTitle: "14 .NET Static Site Samples Built with Bevel"
description: "Browse 14 complete ASP.NET Core static sites in the Bevel repository, with Light and Dark previews and source links for blogs, podcasts, shops, and docs."
order: 4
---

Fourteen complete sample sites live under [`samples/`](https://github.com/khalidabuhakmeh/bevel/tree/main/samples) in the Bevel repository. Each one runs straight from source against ASP.NET Core, Razor, and .NET 10, so you can read a working site, edit its `Data/` files, and adapt it for your own project.

Looking for a standalone repository to fork and deploy with one click? See <xref:community/starters>.

```bash title="Terminal"
# Run any sample locally in Development:
dotnet run --project samples/Bevel.Podcast

# Export plain static files into wwwroot/:
dotnet run --project samples/Bevel.Podcast -c Release \
  -- --bevel-build
```

## Content, docs, and commerce

These four samples include full step-by-step walkthroughs in the docs and cover blogs, events, catalogs, and API references.

### Bevel.SampleBlog: The Bevel Dispatch

::: tabs
### Light

<Screenshot Src="/img/samples/blog-hero-light.png" Alt="The Bevel Dispatch sample blog homepage showing navigation, featured post cards, and editorial typography. (light theme)" Caption="The Bevel Dispatch: essays, drafts, and release notes in plain Markdown." />

### Dark

<Screenshot Src="/img/samples/blog-hero-dark.png" Alt="The Bevel Dispatch sample blog homepage showing navigation, featured post cards, and editorial typography. (dark theme)" Caption="The Bevel Dispatch: essays, drafts, and release notes in plain Markdown." />
:::

A blog with Markdown posts, authors, drafts that drop in Release builds, tag/category/archive pages, a CSV releases table, RSS, Pagefind search, social cards, and a hybrid `/api/search` endpoint running next to static pages.

Explore [`samples/Bevel.SampleBlog`](https://github.com/khalidabuhakmeh/bevel/tree/main/samples/Bevel.SampleBlog) or follow [Build a blog](xref:recipes/blog).

### Bevel.Conference: Bevel Conf 2027

::: tabs
### Light

<Screenshot Src="/img/tutorial/home-final-light.png" Alt="Bevel Conf 2027 conference homepage showing the event hero, venue details, and navigation links. (light theme)" Caption="Bevel Conf 2027: schedules, speakers, and a one-click calendar file for attendees." />

### Dark

<Screenshot Src="/img/tutorial/home-final-dark.png" Alt="Bevel Conf 2027 conference homepage showing the event hero, venue details, and navigation links. (dark theme)" Caption="Bevel Conf 2027: schedules, speakers, and a one-click calendar file for attendees." />
:::

The finished project for Bevel's step-by-step tutorial. It combines YAML speakers, Markdown sessions grouped by day, CSV sponsors, TOML venue details, a `<SpeakerCard />` Markdown component, structured data, and `/calendar.ics`.

Explore [`samples/Bevel.Conference`](https://github.com/khalidabuhakmeh/bevel/tree/main/samples/Bevel.Conference) or walk through the [Conference tutorial](xref:get-started/tutorial).

### Bevel.Ecommerce: Bevel & Bottle

::: tabs
### Light

<Screenshot Src="/img/samples/ecommerce-hero-light.png" Alt="Bevel and Bottle online shop homepage featuring editorial product photography and category navigation. (light theme)" Caption="Bevel and Bottle: a warm, fast storefront built around six fictional products." />

### Dark

<Screenshot Src="/img/samples/ecommerce-hero-dark.png" Alt="Bevel and Bottle online shop homepage featuring editorial product photography and category navigation. (dark theme)" Caption="Bevel and Bottle: a warm, fast storefront built around six fictional products." />
:::

A fictional boutique shop with Markdown products, three categories, CSV photo credits, a TOML shipping policy, responsive WebP images, `Product`/`Offer` JSON-LD, Pagefind search, and a `localStorage` demo cart backed by `catalog.json`.

Explore [`samples/Bevel.Ecommerce`](https://github.com/khalidabuhakmeh/bevel/tree/main/samples/Bevel.Ecommerce) or read [Build a product catalog](xref:recipes/ecommerce).

### Bevel.OpenApiDocs: Petstore API Reference

::: tabs
### Light

<Screenshot Src="/img/recipes/openapi-docs-light.png" Alt="Petstore OpenAPI reference documentation site showing endpoint groups, sidebar navigation, and version pills. (light theme)" Caption="Petstore API Reference: readable REST docs generated straight from openapi.json." />

### Dark

<Screenshot Src="/img/recipes/openapi-docs-dark.png" Alt="Petstore OpenAPI reference documentation site showing endpoint groups, sidebar navigation, and version pills. (dark theme)" Caption="Petstore API Reference: readable REST docs generated straight from openapi.json." />
:::

A static REST API reference driven by a custom `IBevelDataLoader<OpenApiSpec>` using `Microsoft.OpenApi`. It groups endpoints by OpenAPI tag, exports one static page per tag, and publishes `/openapi.json`, `sitemap.xml`, and `robots.txt`.

Explore [`samples/Bevel.OpenApiDocs`](https://github.com/khalidabuhakmeh/bevel/tree/main/samples/Bevel.OpenApiDocs) or follow [Generate static REST API docs from OpenAPI](xref:recipes/openapi-docs).

## Personal sites and creative work

Use these four samples for resumes, podcasts, portfolios, and music sites with rich media, feeds, or print layouts.

### Bevel.Resume: Megan Liu

::: tabs
### Light

<Screenshot Src="/img/samples/resume-home-light.png" Alt="Megan Liu personal resume and engineering portfolio homepage with profile summary and clean Swiss typography. (light theme)" Caption="Megan Liu: a calm home for your story, work history, and contact card." />

### Dark

<Screenshot Src="/img/samples/resume-home-dark.png" Alt="Megan Liu personal resume and engineering portfolio homepage with profile summary and clean Swiss typography. (dark theme)" Caption="Megan Liu: a calm home for your story, work history, and contact card." />
:::

A personal resume and case-study portfolio combining YAML profile data, Markdown roles and case studies, CSV skills, TOML endorsements, JSONL talks, a printable one-page CV (`/print`), `/resume.json`, and a Razor-rendered vCard (`/contact.vcf`).

Explore [`samples/Bevel.Resume`](https://github.com/khalidabuhakmeh/bevel/tree/main/samples/Bevel.Resume).

### Bevel.Podcast: The Facet Frequency

::: tabs
### Light

<Screenshot Src="/img/samples/podcast-home-light.png" Alt="The Facet Frequency podcast homepage with cover artwork, latest episode preview, and guest links. (light theme)" Caption="The Facet Frequency: episodes, transcripts, guests, and feeds under your own roof." />

### Dark

<Screenshot Src="/img/samples/podcast-home-dark.png" Alt="The Facet Frequency podcast homepage with cover artwork, latest episode preview, and guest links. (dark theme)" Caption="The Facet Frequency: episodes, transcripts, guests, and feeds under your own roof." />
:::

A podcast website with Markdown episodes, chapters, transcripts, YAML seasons and guests, CSV sponsors, a progressive audio player, [Pagefind search](xref:extensions/bevel-pagefind), and shared RSS 2.0, Atom 1.0, and JSON Feed 1.1 output.

Explore [`samples/Bevel.Podcast`](https://github.com/khalidabuhakmeh/bevel/tree/main/samples/Bevel.Podcast).

### Bevel.Portfolio: Sora Takahashi Ceramic Studio

::: tabs
### Light

<Screenshot Src="/img/samples/portfolio-home-light.png" Alt="Sora Takahashi Ceramic Studio portfolio homepage displaying museum ceramic photography and artist statement. (light theme)" Caption="Sora Takahashi Ceramic Studio: let the work speak first." />

### Dark

<Screenshot Src="/img/samples/portfolio-home-dark.png" Alt="Sora Takahashi Ceramic Studio portfolio homepage displaying museum ceramic photography and artist statement. (dark theme)" Caption="Sora Takahashi Ceramic Studio: let the work speak first." />
:::

An art portfolio featuring CC0 museum ceramic photography, a `<dialog>` lightbox, exhibition CV, custom `PeriodGrouper`, responsive WebP images, social cards, and `/catalog.json`.

Explore [`samples/Bevel.Portfolio`](https://github.com/khalidabuhakmeh/bevel/tree/main/samples/Bevel.Portfolio).

### Bevel.Band: GLASS HARBOR

::: tabs
### Light

<Screenshot Src="/img/samples/band-home-light.png" Alt="GLASS HARBOR band website homepage with live performance photography, release highlights, and tour links. (light theme)" Caption="GLASS HARBOR: music, press kit, and tour dates your fans can bookmark." />

### Dark

<Screenshot Src="/img/samples/band-home-dark.png" Alt="GLASS HARBOR band website homepage with live performance photography, release highlights, and tour links. (dark theme)" Caption="GLASS HARBOR: music, press kit, and tour dates your fans can bookmark." />
:::

A rock band website with Markdown releases, WAV audio previews, a press kit, Pagefind search, feeds, and a Razor-rendered `/tour.ics` calendar of upcoming dates.

Explore [`samples/Bevel.Band`](https://github.com/khalidabuhakmeh/bevel/tree/main/samples/Bevel.Band).

## Events, products, and communities

These six samples cover wedding announcements, landing pages, nonprofits, crowdfunding, specialty inventories, and local classifieds.

### Bevel.Announcement: Clara & Mateo

::: tabs
### Light

<Screenshot Src="/img/samples/announcement-home-light.png" Alt="Clara and Mateo wedding announcement homepage featuring conservatory photography and weekend schedule details. (light theme)" Caption="Clara and Mateo: a keepsake invitation you can keep online long after the cake is gone." />

### Dark

<Screenshot Src="/img/samples/announcement-home-dark.png" Alt="Clara and Mateo wedding announcement homepage featuring conservatory photography and weekend schedule details. (dark theme)" Caption="Clara and Mateo: a keepsake invitation you can keep online long after the cake is gone." />
:::

A wedding announcement featuring grouped weekend schedule items, story chapters, TOML lodging blocks, a no-JS FAQ, `/schedule.json`, and a Razor-rendered `/wedding.ics` invite.

Explore [`samples/Bevel.Announcement`](https://github.com/khalidabuhakmeh/bevel/tree/main/samples/Bevel.Announcement).

### Bevel.Marketing: Plumb

::: tabs
### Light

<Screenshot Src="/img/samples/marketing-home-light.png" Alt="Plumb product marketing homepage with headline, install command bar, and product metrics. (light theme)" Caption="Plumb: a focused landing page and changelog for something you built." />

### Dark

<Screenshot Src="/img/samples/marketing-home-dark.png" Alt="Plumb product marketing homepage with headline, install command bar, and product metrics. (dark theme)" Caption="Plumb: a focused landing page and changelog for something you built." />
:::

A product landing page with an install command bar, benchmarks, a pricing toggle, a seat estimator, changelog pages, `/pricing.json`, feeds, and a custom `MarketingSocialCard` template.

Explore [`samples/Bevel.Marketing`](https://github.com/khalidabuhakmeh/bevel/tree/main/samples/Bevel.Marketing).

### Bevel.Charity: Cascadia Watershed Trust

::: tabs
### Light

<Screenshot Src="/img/samples/charity-home-light.png" Alt="Cascadia Watershed Trust nonprofit homepage with river photography, mission statement, and program highlights. (light theme)" Caption="Cascadia Watershed Trust: clear impact numbers and upcoming volunteer days." />

### Dark

<Screenshot Src="/img/samples/charity-home-dark.png" Alt="Cascadia Watershed Trust nonprofit homepage with river photography, mission statement, and program highlights. (dark theme)" Caption="Cascadia Watershed Trust: clear impact numbers and upcoming volunteer days." />
:::

A nonprofit site with a Form 990 breakdown, impact estimator, five-year financials table, `/financials.json`, a Razor-rendered `/annual-report.csv`, a Razor-rendered `/workparties.ics` calendar, and feeds.

Explore [`samples/Bevel.Charity`](https://github.com/khalidabuhakmeh/bevel/tree/main/samples/Bevel.Charity).

### Bevel.Fundraiser: Alder & Iron Community Woodshop

::: tabs
### Light

<Screenshot Src="/img/samples/fundraiser-home-light.png" Alt="Alder and Iron Community Woodshop fundraiser homepage with workshop photo and funding progress meter. (light theme)" Caption="Alder and Iron: bring a neighborhood project to life with updates people want to share." />

### Dark

<Screenshot Src="/img/samples/fundraiser-home-dark.png" Alt="Alder and Iron Community Woodshop fundraiser homepage with workshop photo and funding progress meter. (dark theme)" Caption="Alder and Iron: bring a neighborhood project to life with updates people want to share." />
:::

A crowdfunding one-pager with live totals, reward tiers, a budget table, donor ledger, `/campaign.json`, feeds, and a typed `FundraiserSocialCard` that draws funding progress onto share PNGs.

Explore [`samples/Bevel.Fundraiser`](https://github.com/khalidabuhakmeh/bevel/tree/main/samples/Bevel.Fundraiser).

### Bevel.Dealer: Bevel Motors

::: tabs
### Light

<Screenshot Src="/img/samples/dealer-home-light.png" Alt="Bevel Motors classic car showroom homepage featuring vehicle photography, decade chips, and price links. (light theme)" Caption="Bevel Motors: a browseable catalog built for enthusiasts who love the details." />

### Dark

<Screenshot Src="/img/samples/dealer-home-dark.png" Alt="Bevel Motors classic car showroom homepage featuring vehicle photography, decade chips, and price links. (dark theme)" Caption="Bevel Motors: a browseable catalog built for enthusiasts who love the details." />
:::

A classic-car inventory site using custom `EraGrouper` and `PriceBandGrouper` groupers, CSV inspection scores, responsive WebP photos, Pagefind faceted search, a 2-car comparison tray, and a payment estimator backed by `showroom.toml`.

Explore [`samples/Bevel.Dealer`](https://github.com/khalidabuhakmeh/bevel/tree/main/samples/Bevel.Dealer).

### Bevel.Classifieds: Neighborhood Exchange

::: tabs
### Light

<Screenshot Src="/img/samples/classifieds-home-light.png" Alt="Neighborhood Exchange classifieds board homepage with local categories, listings grid, and search trigger. (light theme)" Caption="Neighborhood Exchange: a friendly community board free from feed clutter." />

### Dark

<Screenshot Src="/img/samples/classifieds-home-dark.png" Alt="Neighborhood Exchange classifieds board homepage with local categories, listings grid, and search trigger. (dark theme)" Caption="Neighborhood Exchange: a friendly community board free from feed clutter." />
:::

A community classifieds board with `[Reference]` joins to categories and neighborhoods, a custom `ListingPriceBandGrouper`, `MapStaticPaged`, Pagefind search, multi-facet filters, `/listings.json`, feeds, and a `localStorage` watchlist.

Explore [`samples/Bevel.Classifieds`](https://github.com/khalidabuhakmeh/bevel/tree/main/samples/Bevel.Classifieds).

## Related

- <xref:community/starters>
- <xref:recipes>
- <xref:get-started/quickstart>
- [Make 2027 the Year of Small, Personal Static Sites](/blog/2027-the-year-of-static-sites/)
