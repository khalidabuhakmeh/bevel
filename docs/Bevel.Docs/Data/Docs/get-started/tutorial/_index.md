---
title: "Tutorial: Build a conference site"
seoTitle: "Tutorial: Build a conference site with Bevel and .NET"
description: Build Bevel Conf 2027, a small conference site with speakers, a schedule and a calendar feed, in seven short steps. About an hour, with the .NET 10 SDK.
order: 4
since: "0.1"
---

You are about to build the website for **Bevel Conf 2027**, a made-up two-day conference in Lisbon. It has five speakers, eight sessions, a schedule grouped by day, and a calendar feed attendees can subscribe to.

<Screenshot Src="/img/tutorial/home-final-light.png" Dark="/img/tutorial/home-final-dark.png" Alt="The finished Bevel Conf 2027 home page: a header with Schedule and Calendar links, a hero with the title, tagline and two buttons above a wide photo of a darkened audience facing a lit screen." Caption="Where you end up: the finished home page." />

::: cards cta
- [Start step 1: Create the site](/get-started/tutorial/create-site/){icon=play_arrow} — Begin here. You will have a running page in a few minutes.
:::

> [!NOTE]
> **What you need.** The .NET 10 SDK (see <xref:get-started/install>), a text editor, a terminal and about an hour.

Each step is short. Each step ends with a site you can run, and tells you what you should see.

::: cards
- [1. Create the site](/get-started/tutorial/create-site/){icon=add_circle} — An app, a settings file and a home page.
- [2. Speakers from YAML](/get-started/tutorial/speakers/){icon=groups} — Five people in one YAML file.
- [3. Sessions in Markdown](/get-started/tutorial/sessions/){icon=description} — One Markdown file per talk, linked to its speaker.
- [4. Schedule grouped by day](/get-started/tutorial/schedule/){icon=calendar_month} — Bevel builds the days for you.
- [5. A page per session and speaker](/get-started/tutorial/detail-pages/){icon=article} — Thirteen pages from two lines of routing.
- [6. Calendar feed](/get-started/tutorial/calendar-feed/){icon=event} — A route that is not a page: `calendar.ics`.
- [7. Ship to GitHub Pages](/get-started/tutorial/ship/){icon=publish} — A workflow, a sub-path and a live URL.
:::

::: cards
- [Start step 1: Create the site](/get-started/tutorial/create-site/){icon=play_arrow} — Begin here. You will have a running page in a few minutes.
:::

## Skip ahead

The finished project lives in the repo at [`samples/Bevel.Conference`](https://github.com/khalidabuhakmeh/bevel/tree/main/samples/Bevel.Conference). Every code block in this tutorial comes straight from it. If a step goes sideways, compare your files with the sample. The sample's home page also shows a venue photo, the venue details, sponsors and announcements. They come from three more datasets that work like speakers, so the tutorial skips them.

> [!NOTE]
> **Why a conference?** A conference site has the shapes most sites have: people, items that belong to people, a list grouped by something, and pages for each thing. Learn these and you can build a blog, a docs site or a portfolio.
