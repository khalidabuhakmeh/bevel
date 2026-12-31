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

Bevel 0.15 is out, and it ships the feature I have wanted in a static site generator for years: [Bevel.Editor](xref:extensions/bevel-editor). We also moved the docs and blog to a proper home at `getbevel.dev`.

Every static site developer knows the small friction tax of fixing a typo. You spot a bad sentence in the browser, switch back to your IDE, hunt through `Data/` to remember whether that quote came from YAML, JSON, or Markdown, find the right line, save, and switch back. A lot of work went into 0.15 to kill that loop completely while keeping your production export 100% static HTML.

## Click a component, edit the exact line behind it

In `Development`, `Bevel.Prebuild` now writes a provenance sidecar (`<AssemblyName>.bevel-provenance.json`) that maps every dataset, YAML sequence item, JSON array entry, XML list, Markdown file, custom `IBevelDataLoader` input, and `[Reference]` link back to its exact project-relative file and line range. You never have to add a `SourcePath` property to your records just to make editing work.

Install `Bevel.Editor`, register it, and wrap any Razor block in `<Editable>`:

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

Run `dotnet watch --no-hot-reload`, click **Edit** on the dev toolbar (or press `Alt+Shift+E`), and every wrapped region lights up with its file name and line number. We already dogfooded `<Editable>` right here on `getbevel.dev`.

<Screenshot Src="/img/bevel-editor/pick-mode-light.png" Dark="/img/bevel-editor/pick-mode-dark.png" Alt="The Bevel docs home page in Edit mode with the Testimonials section and quote cards outlined and a file provenance badge." Caption="Edit mode highlights wrapped Razor regions and shows the exact file and line behind each component." />

Click any outlined region and a docked drawer opens beside your page, scrolled directly to the item's line range.

<Screenshot Src="/img/bevel-editor/drawer-light.png" Dark="/img/bevel-editor/drawer-dark.png" Alt="A Bevel documentation page with the Bevel.Editor docked drawer open on the right, showing Markdown front matter and body tabs, line numbers, and Save controls." Caption="Edit Markdown front matter, YAML, JSON, or XML in the docked drawer with live validation and watch-aware reload." />

## The engineering details that make it hold up

Most visual editors either wrap your DOM in extra `<div>` tags that wreck CSS Grid layouts, or ship a heavy JavaScript bundle. `Bevel.Editor` avoids both.

- **Comment boundaries, zero layout shift.** In `Development`, `<Editable>` emits HTML comments (`<!--bevel:edit:start:N-->`) instead of wrapper elements, so CSS Grid, Flexbox, `<table>` rows, and `:nth-child` selectors stay untouched. In `Production` and `--bevel-build` exports, `<Editable>` renders only its child content and the provenance file is deleted.
- **No silent overwrites or broken builds.** Every save checks the file's SHA-256 ETag (`409` if you edited the file in your IDE while the drawer was open) and validates YAML, JSON, XML, and Markdown front matter before touching disk (`422` with the exact line and column).
- **Keyboard-first flow with IDE deep links.** Jump between regions with `j` and `k` (or `Alt+J` / `Alt+K` while editing), switch `.md` files between **Raw** and **Frontmatter + Body**, save with `Cmd+S` / `Ctrl+S`, or click **Open in IDE** to jump straight to that line in Rider, VS Code, Cursor, or Zed.
- **Loopback-only security.** Editor endpoints run only in `Development`, require `127.0.0.1` or `::1`, check same-origin headers, and refuse writes outside tracked content files (never `.cs`, `.razor`, `.csproj`, `.env*`, or `appsettings*.json`).

## A cleaner DevTools dock and extension seam

To give `Bevel.Editor` a proper home without cluttering the page, 0.15 also overhauled the Bevel DevTools toolbar. It now sits as a compact 492 px icon dock with a short build hash, a dirty dot, corner status indicators, non-zero count badges, chamfered tooltips, and a tabbed inspector card.

Under the hood, a new `IBevelDevToolsAction` seam (`AddBevelDevToolsAction<TAction>()`) lets opt-in packages add interactive buttons to the closed-Shadow-DOM toolbar while keeping core DevTools strictly read-only.

## Local editing plus headless CMS in one app

Not everyone on a team wants to clone a Git repo to fix a paragraph. Because Bevel compiles any data source at build time, you can run both workflows side by side in the same ASP.NET Core project:

- **Developers and technical writers** edit Markdown, YAML, and JSON locally with `Bevel.Editor` and `dotnet watch --no-hot-reload`.
- **Marketing and editorial teams** publish entries in Contentful, Sanity, or another API-backed CMS, pulled at build time with a custom `IBevelDataLoader` as shown in [Load content from a headless CMS](xref:recipes/headless-cms).

Both feed the same strongly typed `ISiteData` model and export to plain HTML with no CMS runtime to patch in production. If you are weighing local Git editing against an enterprise CMS, read [.NET CMS alternatives and static sites](/blog/dotnet-cms-alternatives-static-sites/).

## Welcome to `getbevel.dev`

Alongside 0.15, the docs, the [Open Graph social card builder](xref:extensions/bevel-socialcards/builder), and this blog moved from GitHub Pages sub-paths to `https://getbevel.dev/`. Old `khalidabuhakmeh.github.io/bevel/` links permanently redirect here.

Read the full [0.15.0 Changelog](xref:help/changelog) for every detail, then try it out:

- Walk through [Bevel.Editor](xref:extensions/bevel-editor) to add visual editing to your site.
- Start a new project in five minutes with the [Bevel quickstart](xref:get-started/quickstart).
- Evaluating static-first architecture for a .NET docs portal, marketing site, or headless CMS front end? See [Bevel services](/services/) or join [GitHub Discussions](https://github.com/khalidabuhakmeh/bevel/discussions).
