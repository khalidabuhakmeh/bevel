---
title: FAQ
description: Short answers about Bevel, including requirements, Markdown, routes, hosting, dynamic endpoints and versions.
order: 2
since: "0.1"
---

## What do I need to use Bevel?

The .NET 10 SDK or later and an ASP.NET Core project that uses the Web SDK (`Microsoft.NET.Sdk.Web`). Add the package with `dotnet add package Bevel`.

## Is Bevel stable?

Bevel is pre-1.0, so APIs can change between minor versions. Read the <xref:help/changelog> when you upgrade.

## Does Bevel render Markdown?

Not in core. Bevel reads Markdown files, binds the front matter to your record, and gives you the body as `RawMarkdown`. You can render it yourself with your own Markdig setup (see <xref:recipes/markdown-extensions>), or add the optional `Bevel.Markdown` package (`dotnet add package Bevel.Markdown`), which renders it and adds a table of contents, excerpts, word counts and reading time. See <xref:extensions/bevel-markdown>.

## Where do I declare URLs?

In `Program.cs`, with `MapStatic`. Data carries no routes. Setting `routePattern` or `routeKey` in `bevel.json` fails the build ([[BEVEL030]]).

## Can I use `@page` in a component?

No. A component that declares `@page "/x"` is rejected. Bevel routes pages only through `MapStatic`.

## Do I need a server?

Only to build. The export writes plain HTML, so any static host serves it. On a static host, Bevel does not run, so set up 404 pages and redirects in the host's settings.

## Can I mix static pages with dynamic endpoints?

Yes. Plain `app.MapGet` endpoints are not Bevel routes. They are never exported and always run live. The sample blog has a live `/api/search` next to its static pages.

## How does Bevel know to rebuild my data?

The prebuild skips itself when no input changed. It tracks files under `Data/`, files a data source read, `appsettings*.json`, `bevel.json` and the build environment. Set `BevelPrebuildAlwaysRun` for a loader that reads a database. See <xref:help/performance>.

## Why are my drafts in the export?

You built in Debug. Debug builds run build-time code as `Development`. Export with `-c Release`. See <xref:help/troubleshooting#drafts-showed-up-in-my-export>.

## Can I host under a sub-path like GitHub Pages?

Yes. Set <xref:BevelOptions.PathBase> to `/repo`. Links and asset URLs gain the prefix. The export layout does not change. The templates take `--base-path /repo` to set it up for you.

## Can two posts have the same slug?

Not if you add `[Unique]` to `Slug`. The build then fails with [[BEVEL079]] and names both files. Without it, Bevel does not check.

## How do I make tag and archive pages?

Put `[GroupBy]` or `[GroupByDate]` on a member. Bevel builds a dataset you can map to pages. See <xref:recipes/tags-and-archives>.

## How do I add search?

Yes. Add the opt-in `Bevel.Pagefind` package for full-text search with Pagefind (<xref:extensions/bevel-pagefind>), or write a JSON index with `BevelResults.Json`. Core Bevel stays free of an indexer. See <xref:recipes/search-index>.

## Does Bevel add schema.org or JSON-LD markup?

<Since Version="0.7" />

Not by default. The opt-in `Bevel.StructuredData` package writes safe JSON-LD for your pages. Structured data by itself is not a generic ranking factor. It can make a page eligible for rich results, and Google decides whether one appears. See <xref:extensions/bevel-structureddata/why>.

## Can I use a different folder than `wwwroot`?

Yes. Set `OutputPath`, or pass a folder to `--bevel-build`. See <xref:reference/cli-and-environment>.

## Where is the license?

Bevel is MIT licensed. See [LICENSE](https://github.com/khalidabuhakmeh/bevel/blob/main/LICENSE).

## How can I support Bevel?

Bevel is free and MIT-licensed. If it saves you time, you can sponsor its development through [GitHub Sponsors](https://github.com/sponsors/khalidabuhakmeh). Bug reports, docs fixes and showing off your site with a [badge](xref:community/badges) help too.

## Related

- <xref:help/troubleshooting>
- <xref:get-started/quickstart>
