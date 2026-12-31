---
title: Why Bevel
seoTitle: "Why Bevel: static site generation for .NET developers"
description: Why building pages ahead of time suits .NET developers, and how Bevel keeps the developer experience great.
order: 6
since: "0.1"
---

Static generation builds every page once, during `dotnet build` and export, instead of computing it on each HTTP request. You keep ASP.NET Core, Razor components, and C# types while shipping plain HTML files.

<Screenshot Src="/img/get-started/build-vs-request-light.png" Dark="/img/get-started/build-vs-request-dark.png" Alt="Side-by-side comparison of a traditional request-time app querying a database on every hit versus a Bevel site that validates, links, and renders Razor pages once at build time." Caption="Bevel moves parsing, validation, and rendering from every HTTP request to build time." />

## Plan the whole site up front

Most public sites change only when you publish content or update code. You already know your content files, your routes, and your groups ahead of time. Building them once means visitors download finished HTML immediately.

## What your visitors get

Every visitor receives pre-rendered HTML from disk or a CDN edge:

- **Speed.** Each page is a finished HTML file. Nothing needs to render when someone opens it.
- **Reliability.** No database or app server runs per request, so traffic spikes stay cheap and boring.
- **Search visibility.** Complete HTML is immediately readable by search engines and link previews.

## What you get

You write normal .NET code with compile-time guarantees:

- **Typed data.** Your content files become C# records. Your pages read them with full IntelliSense.
- **Build-time checks.** Missing fields, duplicate slugs, and broken references fail `dotnet build` before deployment.
- **Files you own.** The export outputs plain HTML, CSS, and assets you can host on any static host or serve from ASP.NET Core.

## The plan for a conference site

Here is how those decisions look for the conference site you build in the tutorial:

- **Content.** Five speakers in one YAML file. One Markdown file per session, each naming its speaker.
- **Pages.** A home page, a schedule, and one page for every session and speaker. Every URL is known at build time.
- **Precomputed groups.** The schedule is grouped by day, and a calendar feed lists every session. Bevel computes both once during export.
- **Validation.** Every session must point at a speaker who exists. A broken reference fails on your machine instead of in production.

See <xref:get-started/how-bevel-works> for the code behind each step.

## Related

- <xref:get-started/quickstart> — Create a site from a template and see it run.
- <xref:get-started/tutorial> — Plan and build the conference site above from an empty folder.
- <xref:get-started/how-bevel-works> — Files, typed data, pages, and export in one picture.
- [Static vs. dynamic websites for .NET teams](/blog/static-vs-dynamic-website-dotnet/) — Decide when to pre-render HTML, stay dynamic, or go hybrid.
- [Blazor SEO and static HTML with Razor components](/blog/blazor-seo-static-html-razor-components/) — How build-time Razor HTML improves crawlability and Core Web Vitals.
- [DocFX alternatives and C# static site generators](/blog/docfx-alternatives-dotnet-static-sites/) — Compare DocFX, Statiq, Blazor Static SSR, and Bevel.
