---
title: "Bevel 0.15 and Bevel.Editor: visual editing for static sites"
description: See what shipped in Bevel 0.15, including Bevel.Editor for local inline editing of Markdown, YAML, and JSON, plus the move to getbevel.dev.
seoTitle: "Bevel 0.15: Visual Inline Editing for .NET Static Sites"
date: 2026-12-22
tags:
  - Release
  - Bevel.Editor
  - ASP.NET Core
  - Showcase
---

Bevel 0.15 is out, and the docs have a new home at `getbevel.dev`. The headline release is [Bevel.Editor](xref:extensions/bevel-editor), an optional Development-only package that lets you click any data-backed Razor component in your browser and edit its source Markdown, YAML, JSON, or XML file in place.

Static sites win on speed, security, and hosting cost, yet .NET teams often hesitate because editing content feels disconnected from the rendered page. `Bevel.Editor` closes that gap without adding a database or a runtime CMS to production.

## Click a component, edit its backing file

In Development, `Bevel.Prebuild` writes a local provenance sidecar that tracks which files and line ranges produced every dataset and list item. Wrap any Razor block in `<Editable>`, register `AddBevelEditor()`, and run `dotnet watch --no-hot-reload`.

```bash title="Terminal"
dotnet add package Bevel.Editor
```

```csharp title="Program.cs" nocompile
using Bevel.Editor;

builder.Services.AddBevel();
builder.Services.AddBevelEditor(o =>
{
    o.Ide = EditorIde.Rider; // VsCode, Rider, Cursor, or Zed
});
```

```razor title="Components/Testimonials.razor"
@using Bevel.Editor

<Editable Model="@item" Context="t">
  <figure class="testimonial">
    <blockquote><p>@t.Quote</p></blockquote>
    <figcaption>@t.Name</figcaption>
  </figure>
</Editable>
```

Click **Edit** on the Bevel dev toolbar (or press `Alt+Shift+E`) to outline every editable region on the page. Hovering shows the exact source file and line number.

<Screenshot Src="/img/bevel-editor/pick-mode-light.png" Dark="/img/bevel-editor/pick-mode-dark.png" Alt="The Bevel docs home page in Edit mode with the Testimonials section and quote cards outlined and a file provenance badge." Caption="Edit mode highlights wrapped Razor regions and displays the exact file and line behind each component." />

Click any highlighted region to open its source file in a docked drawer beside your live page.

<Screenshot Src="/img/bevel-editor/drawer-light.png" Dark="/img/bevel-editor/drawer-dark.png" Alt="A Bevel documentation page with the Bevel.Editor docked drawer open on the right, showing Markdown front matter and body tabs, line numbers, and Save controls." Caption="Edit Markdown front matter, YAML, JSON, or XML in the docked drawer with live validation and watch-aware reload." />

## Built for real day-to-day authoring

`Bevel.Editor` ships with zero external frontend dependencies and stays out of your layout and production build.

- **Zero layout impact.** In Development, `<Editable>` emits HTML comment markers rather than wrapper `<div>` elements, so CSS Grid, Flexbox, and `<table>` layouts stay untouched. In Production and `--bevel-build` exports, it emits nothing at all.
- **Markdown split view and JSON formatting.** Edit `.md` files in **Raw** or **Frontmatter + Body** mode, and format `.json` files in one click.
- **Pre-save syntax checks and conflict protection.** Invalid YAML, JSON, XML, or front matter returns HTTP `422` with the exact line and column before touching disk. Every save checks a SHA-256 ETag (`409` on conflict) so you never silently overwrite an edit made in your IDE.
- **Keyboard-first navigation.** Jump between regions with `j` / `k` (or `Alt+J` / `Alt+K` while editing), save with `Cmd+S` / `Ctrl+S`, and open the exact file and line in Rider, VS Code, Cursor, or Zed with **Open in IDE**.
- **Strict local guardrails.** Editor endpoints run only in `Development`, require a loopback connection (`127.0.0.1` / `::1`), enforce same-origin headers, and restrict writes strictly to tracked content files.

## Pair local visual editing with a headless CMS

Not every contributor wants to clone a Git repository. Because Bevel compiles any data source at build time, teams can combine two workflows in one ASP.NET Core project:

- **Developers and technical writers** edit Markdown, YAML, and JSON in Git with `Bevel.Editor` and `dotnet watch --no-hot-reload`.
- **Marketing and editorial teams** publish entries in Contentful, Sanity, or another API-backed CMS, pulled at build time with a custom `IBevelDataLoader` as shown in [Load content from a headless CMS](xref:recipes/headless-cms).

Both workflows compile into the same strongly typed `ISiteData` model and export to plain HTML with zero CMS runtime in production.

## Welcome to getbevel.dev

Alongside 0.15, the Bevel documentation, [Open Graph social card builder](xref:extensions/bevel-socialcards/builder), and this blog moved from GitHub Pages sub-paths to `https://getbevel.dev/`. Old `khalidabuhakmeh.github.io/bevel/` URLs redirect permanently to their new homes.

Read the full [0.15.0 Changelog](xref:help/changelog) for every improvement, including strict Markdown component checks and expanded responsive image helpers.

## Try Bevel 0.15 today

- Walk through [Bevel.Editor](xref:extensions/bevel-editor) to add visual editing to an existing site.
- Start a new project in five minutes with the [Bevel quickstart](xref:get-started/quickstart).
- Evaluating static-first architecture for a .NET documentation portal, marketing site, or headless CMS front end? Join [GitHub Discussions](https://github.com/khalidabuhakmeh/bevel/discussions) or reach out to [Khalid Abuhakmeh](https://khalidabuhakmeh.com).
