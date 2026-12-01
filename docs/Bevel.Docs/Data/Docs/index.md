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

You keep your content in files. Bevel does the rest.

::: steps
### You add files

You put Markdown, JSON, YAML, or XML under `Data/`. You describe each collection with a C# record.

### Bevel types them

At build time, Bevel reads every file and checks it. You get `ISiteData` with one typed property per collection.

### You export plain HTML

You map Razor pages with `MapStatic`. While you work, they render live. One command writes them as static files.
:::

![Diagram: files under Data/ go through a build-time data step into typed ISiteData. Razor pages mapped with MapStatic read it and render live while you develop, or as static files on export.](/img/how-it-works.svg)

---

## Start here

Pick the path that fits where you are.

::: cards
- [Quickstart](/get-started/quickstart/){icon=bolt} — You create a site and see it run in five minutes.
- [Tutorial](/get-started/tutorial/){icon=format_list_numbered} — You build a conference site from empty folder to published pages.
- [Bevel.Markdown](/content/bevel-markdown/){icon=article} — You add the optional package to render Markdown and get excerpts and reading time.
- [Guides](/content/){icon=menu_book} — You learn data, pages, and deployment one task at a time.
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
