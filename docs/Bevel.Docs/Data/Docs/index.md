---
title: Bevel documentation
description: Build static sites with ASP.NET Core. Bevel turns your files into typed data and renders Razor pages at build time.
---

# Razor in.<br> Plain HTML out.

Bevel adds static pages to the ASP.NET Core app you already know. You write Razor components and drop your content in `Data/`. Bevel builds plain HTML you can host anywhere.

[Get started](/get-started/quickstart/) [Follow the tutorial](/get-started/tutorial/)

```bash title="Terminal"
dotnet new install Bevel.Templates
dotnet new bevel -n MySite
```

---

## How it works

Your content stays in plain files. Bevel turns it into typed data and HTML in three steps.

::: steps
### You add files

You put Markdown, JSON, YAML, or XML under `Data/`. You describe each collection with a C# record.

### Bevel types them

At build time, Bevel reads every file and checks it. You get [`ISiteData`](xref:content/datasets) with one typed property per collection.

### You export plain HTML

You map Razor pages with [`MapStatic`](xref:pages/map-static). While you work, they render live. One command writes them as static files.
:::

<ol class="flow" aria-label="From files to plain HTML">
<li class="flow__col"><span class="flow__node"><b>Data/ files</b><small>md·json·yaml·xml</small></span></li>
<li class="flow__col"><span class="flow__node flow__node--key"><b>Prebuild</b><small>at build time</small></span><i class="flow__arrow" aria-hidden="true"></i><span class="flow__node"><b><code>ISiteData</code></b><small>typed C# data</small></span></li>
<li class="flow__col"><span class="flow__node"><b>Razor pages</b><small>MapStatic routes</small></span><i class="flow__arrow flow__arrow--fork" aria-hidden="true"></i><ul class="flow__out"><li class="flow__node flow__node--out"><b>Live pages</b><small>while developing</small></li><li class="flow__node flow__node--out"><b>Static files</b><small>on export</small></li></ul></li>
</ol>

---

## Start here

Run a working site in five minutes, or build a full one step by step.

::: cards
- [Quickstart](/get-started/quickstart/){icon=bolt} — Create a site from a template and see it run in five minutes.
- [Tutorial](/get-started/tutorial/){icon=format_list_numbered} — Build a conference site from an empty folder to published pages.
:::

Already running a site? Go straight to these.

::: cards compact
- [Extensions](/extensions/){icon=extension} — Optional packages, like Bevel.Markdown, that save you setup work.
- [Content and data](/content/){icon=menu_book} — Load Markdown, JSON and YAML into typed data, one task at a time.
:::

---

## See what people build

Three sites, all built with Bevel and exported as plain HTML. Each one is a project you can read, run and copy.

::: showcase
- [Bevel Conf](/get-started/tutorial/){img=conference-home-thumb} — A conference site with speakers, a schedule and a calendar feed. You build it in the tutorial.
- [Bevel Dispatch](/recipes/blog/){img=blog-home-thumb} — A blog with Markdown posts, tags and a release table loaded from CSV.
- [Bevel & Bottle](/recipes/ecommerce/){img=ecommerce-home-thumb} — A small shop with products, collections and a page for every item.
:::

---

## A peek at the code

Follow one talk from a Markdown file to a page. This is real code from the conference site you build in the tutorial.

::: tabs
### 1. The content

You write the talk as Markdown. The front matter holds the facts. `speakerId` points at a speaker in another file.

<<< @/samples/Bevel.Conference/Data/Sessions/keynote-static-first.md

### 2. The record

You describe a session once, as a C# record. Bevel checks every file against it at build time, and turns `speakerId` into a real `Speaker`.

<<< @/samples/Bevel.Conference/Data/Sessions/Session.cs#sessions-record

### 3. The page

You write the talk's page as a Razor component. Bevel hands it one `Session` through the `Session` parameter. The speaker is already there, so `Session.Speaker.Name` just works.

<<< @/samples/Bevel.Conference/Pages/SessionPage.razor {18,24}

### 4. The route

One line gives every session its own page. Bevel renders `SessionPage` once per session and fills `{Slug}` from each one. Run the export, and each page becomes a plain HTML file.

<<< @/samples/Bevel.Conference/Program.cs#session-route

### 5. Reuse it

The schedule lists every talk with a small `SessionCard` component. `Links.To(Session)` links each card to the page from step 4, with no URL strings to keep in sync.

<<< @/samples/Bevel.Conference/Components/SessionCard.razor {5,7}
:::
