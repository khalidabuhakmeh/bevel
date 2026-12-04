---
title: Why structured data
description: The back story of schema.org and JSON-LD, what structured data does and does not do, real case studies, and when it is not worth adding to your site.
order: 1
since: "0.7"
---

**Short version.** Structured data describes your page to machines in a standard vocabulary. It can make a page *eligible* for certain search features. It is not, by itself, a generic ranking factor, it guarantees nothing, and Google has retired several of the features it once powered. Add it where the facts are real, visible on the page and worth maintaining. Skip it otherwise.

```json title="What it looks like" nocompile
{
  "@context": "https://schema.org",
  "@type": "BlogPosting",
  "headline": "Hello, Bevel",
  "datePublished": "2026-12-03"
}
```

> [!NOTE]
> **Checked on 2026-12-03.** Everything on this page was checked against the linked sources on that date. Search features change often. Google's [documentation](https://developers.google.com/search/docs/appearance/structured-data/search-gallery) and [updates page](https://developers.google.com/search/updates) decide what Google supports today. Check them before you rely on a feature.

## The back story

Schema.org began on June 2, 2011, when Bing, Google and Yahoo announced it as a shared vocabulary for marking up web pages. Yandex joined as a founding partner. It is a community-maintained vocabulary, not a standards body, and it does not promise that every type is used by every consumer ([Google's announcement](https://developers.google.com/search/blog/2011/06/introducing-schemaorg-search-engines), [schema.org: about](https://schema.org/docs/about.html), [schema.org: FAQ](https://schema.org/docs/faq.html)).

The first formats were Microdata and RDFa, which weave the vocabulary into your visible HTML. [JSON-LD](https://www.w3.org/TR/json-ld11/) publishes the same facts as a block of JSON, separate from your markup. Google expanded its JSON-LD support in January 2015 ([Google blog](https://developers.google.com/search/blog/2015/01/new-structured-data-testing-tool)). Today Google supports JSON-LD, Microdata and RDFa, and recommends JSON-LD ([Google intro](https://developers.google.com/search/docs/appearance/structured-data/intro-structured-data)).

### How Google pruned rich results

A *rich result* is a search result with extra detail, such as an event date or breadcrumb trail. Structured data can make a page eligible for one. Google decides whether it appears, and over the years it has removed several types:

| When | What changed | Source |
| --- | --- | --- |
| 2023 | FAQ rich results restricted and HowTo deprecated. | [Google blog](https://developers.google.com/search/blog/2023/08/howto-faq-changes) |
| 2024 | The sitelinks search box was removed. | [Google blog](https://developers.google.com/search/blog/2024/10/sitelinks-search-box) |
| 2025-01-23 | Breadcrumbs stopped showing in mobile results. Desktop is unchanged. | [Google blog](https://developers.google.com/search/blog/2025/01/simplifying-breadcrumbs) |
| 2025 | Google announced several structured-data feature removals in June; its November updates clarified Dataset Search and Practice Problem changes. | [Google blog](https://developers.google.com/search/blog/2025/06/simplifying-search-results), [updates](https://developers.google.com/search/updates) |
| 2026-05-07 | FAQ rich results ended. | [Google updates](https://developers.google.com/search/updates) |

The lesson is practical. Do not build a content strategy on one rich-result type. Describe your real content accurately, and treat any visual feature as a bonus Google can take away.

## What it does

Structured data can help Google understand a page and make it eligible for features such as article, event, breadcrumb or organization displays. It can also give Bing a clue about the meaning of a page ([Bing Webmaster Tools](https://blogs.bing.com/webmaster/2018/7/Introducing-JSON-LD-Support-in-Bing-Webmaster-Tools/)). For a Bevel site, the practical reason is to say who wrote an article, where a page sits in your site, or when a public event happens, in a consistent, machine-readable form.

## What it does not do

- **Structured data by itself is not a generic ranking factor.** A structured-data manual action removes rich-result eligibility but does not affect ranking ([Google blog](https://developers.google.com/search/blog/2020/08/rich-results-search-console), [policies](https://developers.google.com/search/docs/appearance/structured-data/sd-policies)).
- **It guarantees nothing.** Passing the Rich Results Test does not promise a rich result ([Google intro](https://developers.google.com/search/docs/appearance/structured-data/intro-structured-data)).
- **AI search needs none.** Google says AI Overviews and AI Mode need no special schema.org markup ([Google AI guide](https://developers.google.com/search/docs/fundamentals/ai-optimization-guide)).
- **Bing gives no promise either.** Its [webmaster guidelines](https://www.bing.com/webmasters/help/webmaster-guidelines-30fba23a) say structured data may help grounding but guarantees no visibility.
- **It does not replace Open Graph metadata.** Most link previews use HTML metadata such as Open Graph; Discord also documents a top-level JSON-LD `VideoObject` path for video previews. JSON-LD therefore does not replace Open Graph metadata ([Open Graph protocol](https://ogp.me/), [Slack](https://docs.slack.dev/messaging/unfurling-links-in-messages), [LinkedIn](https://www.linkedin.com/help/linkedin/answer/a521928), [Mastodon](https://docs.joinmastodon.org/entities/PreviewCard/), [Discord](https://docs.discord.com/developers/link-previews/overview)). For link-preview images, see <xref:extensions/bevel-socialcards>.
- **It does not replace visible content.** Markup must match what the reader sees ([Google intro](https://developers.google.com/search/docs/appearance/structured-data/intro-structured-data)).

The documentation of OpenAI and Perplexity does not say they use schema.org markup ([OpenAI bots](https://developers.openai.com/api/docs/bots), [Perplexity crawlers](https://docs.perplexity.ai/docs/resources/perplexity-crawlers)), so this page makes no claim about them.

## What people report

Google publishes case studies from sites that added structured data. Read them as *correlation*:

- Eventbrite reported a roughly 100% increase in the typical year-over-year growth of Google Search traffic to event-listing pages in the month after the new Event Search experience launched; it said other ongoing SEO work made attribution difficult ([case study](https://developers.google.com/search/case-studies/eventbrite-case-study)).
- Rakuten Recipe reported 2.7× traffic to all recipe pages from search engines and average session duration 1.5× longer than before. This is an observational case study, not proof that structured data alone caused the change ([case study](https://developers.google.com/search/case-studies/rakuten-case-study)).
- Google's introduction cites Rotten Tomatoes (a 25% higher click-through rate) and Food Network (35% more visits) ([Google intro](https://developers.google.com/search/docs/appearance/structured-data/intro-structured-data)).

> [!NOTE]
> **Correlation, not proof.** These companies changed more than their markup, and they are large sites in categories Google highlights. Your result can differ. Google suggests a before-and-after test on a set of stable pages before you roll out widely ([Google intro](https://developers.google.com/search/docs/appearance/structured-data/intro-structured-data)).

## When it is not worth it

Skip structured data, or a given type, when:

- **No feature or consumer uses it.** Google defines rich results for a limited set of types. Schema.org defines far more, but defining a type does not mean anyone reads it ([search gallery](https://developers.google.com/search/docs/appearance/structured-data/search-gallery)).
- **The facts are not on the page.** Markup for content a reader cannot see breaks Google's [policies](https://developers.google.com/search/docs/appearance/structured-data/sd-policies).
- **Maintaining it costs more than it returns.** Prices, dates and ratings in markup must stay true.
- **Reviews would be fake or self-serving.** Reviews of your own business on your own site get no stars ([review snippet guide](https://developers.google.com/search/docs/appearance/structured-data/review-snippet)).
- **Your events are virtual-only.** Google's event experience requires a physical location, so it does not support them ([event guide](https://developers.google.com/search/docs/appearance/structured-data/event)).
- **You have no real products or apps.** Product and SoftwareApplication need a genuine offer, rating or review ([product snippet guide](https://developers.google.com/search/docs/appearance/structured-data/product-snippet), [software app guide](https://developers.google.com/search/docs/appearance/structured-data/software-app)).

## What Bevel adds

- **Safe output.** A `</script` or `<!--` inside your text cannot close the element early. The package escapes `<`, `>` and `&` in the JSON and has no API that accepts raw JSON text. See [Check it](xref:extensions/bevel-structureddata/validation).
- **Linked nodes.** One `@graph` per page, with stable absolute `@id` values.
- **Honest advice.** It reports what Google *recommends* and never invents a value for you.
- **A safety net.** The export fails closed on invalid JSON-LD.

## Further reading

How other generators document structured data:

- [Hugo embedded templates](https://gohugo.io/templates/embedded/): the schema, Open Graph and Twitter templates that ship with Hugo.
- [jekyll-seo-tag](https://github.com/jekyll/jekyll-seo-tag): the Jekyll plugin that writes JSON-LD and social tags.
- [Docusaurus SEO](https://docusaurus.io/docs/seo): how Docusaurus handles structured data and metadata.
- [Astro integrations](https://astro.build/integrations/?search=seo): community SEO and JSON-LD integrations for Astro.
- [Eleventy plugins](https://www.11ty.dev/docs/plugins/): the Eleventy plugin directory.
- [Next.js JSON-LD guide](https://nextjs.org/docs/app/guides/json-ld): rendering JSON-LD in a Next.js app.

Standards and Google guidance:

- [Introduction to structured data](https://developers.google.com/search/docs/appearance/structured-data/intro-structured-data)
- [Search gallery](https://developers.google.com/search/docs/appearance/structured-data/search-gallery)
- [Structured data policies](https://developers.google.com/search/docs/appearance/structured-data/sd-policies)
- [Search Central updates](https://developers.google.com/search/updates)
- [Schema.org: about](https://schema.org/docs/about.html)
- [JSON-LD 1.1](https://www.w3.org/TR/json-ld11/)
- [Bing webmaster guidelines](https://www.bing.com/webmasters/help/webmaster-guidelines-30fba23a)

## Related

- <xref:extensions/bevel-structureddata>
- <xref:extensions/bevel-structureddata/setup>
- <xref:extensions/bevel-socialcards>
