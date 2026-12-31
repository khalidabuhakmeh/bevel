---
title: Bevel.Editor
description: Highlight data-backed Razor regions from the Bevel dev toolbar and edit their source files locally in a docked drawer during Development.
order: 12
since: "0.15"
---

Use **Bevel.Editor** to jump straight from a rendered component in your browser to the Markdown, YAML, JSON, or XML file
that produced it. Wrap any component in `<Editable>`, toggle **Edit** in the Bevel dev toolbar, and edit the backing
data file in a docked drawer without leaving your local development loop.

```bash title="Terminal"
dotnet add package Bevel.Editor
```

```csharp title="Program.cs" nocompile
using Bevel.Editor;

builder.Services.AddBevel();
builder.Services.AddBevelEditor();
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

Run your site with `dotnet watch` (or `dotnet run`). Click **Edit** on the Bevel dev toolbar (or press `Alt+Shift+E`) to
outline every editable region on the page, then click any region to open its source file in the drawer.

<Screenshot Src="/img/bevel-editor/pick-mode-light.png" Dark="/img/bevel-editor/pick-mode-dark.png" Alt="The Bevel docs home page in Edit mode. The compact Bevel dev toolbar at the bottom shows the Edit button active with a count of 4. The Testimonials section and its three quote cards are outlined with dashed borders, and hovering over the second card displays the badge Testimonials (testimonials.yml:19)." Caption="Edit mode highlights every wrapped region and shows which file and line produced it." />

## Editing in the drawer

Click any outlined region to open the docked drawer on the right while keeping your page visible on the left.

<Screenshot Src="/img/bevel-editor/drawer-light.png" Dark="/img/bevel-editor/drawer-dark.png" Alt="A Bevel documentation page with the Bevel.Editor docked drawer open on the right. The drawer header shows Data/Docs/get-started/local-development.md with a MARKDOWN badge, region jumper controls, a Raw and Frontmatter + Body view toggle, Revert and Save buttons, and a line-numbered editor." Caption="The docked drawer opens the backing file in place with format helpers and keyboard navigation." />

The drawer includes lightweight helpers built with zero external dependencies:

- **Line-numbered raw editor.** Auto-scrolls to and highlights the clicked item's line range in multi-item files, with
  `Tab` indentation, `Revert`, and dirty-state tracking.
- **Markdown split view.** Switch `.md` files between **Raw** and **Frontmatter + Body** to edit YAML front matter and
  prose separately.
- **JSON formatting.** Pretty-print `.json` files with **Format JSON** and catch syntax mistakes before saving.
- **Pre-save syntax validation.** Before writing to disk, the server validates JSON, YAML, Markdown front matter, and
  XML. Syntax errors return HTTP `422` with the exact line and column so you do not break `dotnet watch` (with a **Save
  anyway** override when you need it).
- **Conflict detection.** Every save sends the file's SHA-256 ETag. If you edited the same file in your IDE while the
  drawer was open, Bevel.Editor returns HTTP `409` and lets you reload from disk or overwrite explicitly.
- **Live-reload aware.** Saving writes atomically and preserves LF/CRLF line endings. Bevel's in-process live reloader
  (`/_bevel/live`) refreshes the page automatically under both `dotnet watch` and `dotnet run` while keeping Edit mode
  active. If `DevTools.LiveReload` is disabled, the drawer waits for a rebuild under `dotnet watch --no-hot-reload` or
  reminds you to restart under plain `dotnet run`.

## How Bevel.Editor finds your files

In `Development` builds, `Bevel.Prebuild` writes a local provenance sidecar (`<AssemblyName>.bevel-provenance.json`)
next to your compiled app. It records which project-relative files and line ranges backed every dataset and list item.

When `<Editable Model="@value">` renders during a local `Development` request, Bevel.Editor resolves `Model` in order:

- **Datasets and list items.** Matches whole datasets (`Data.Testimonials`) and individual items (`item`) by reference,
  even when your record does not declare a `SourcePath` property. For YAML sequences, JSON arrays, and XML lists, it
  records the item's exact line range and scrolls the drawer directly to those lines.
- **LINQ slices and tuples.** Handles filtered or sliced enumerables (`Data.Testimonials.Take(3)`) and multi-model
  tuples (`Model="@((Page, Sponsor))"`) by surfacing each backing file as a tab in the drawer.
- **`[Reference]` links.** When an item carries `[Reference]` properties (such as a post pointing at an author), the
  referenced dataset's source file appears as a secondary file chip in the drawer.
- **Custom loaders and overrides.** Files registered through `BevelLoadContext.RegisterInputFile` in an
  `IBevelDataLoader` are tracked automatically. Pass `File="Data/site.yml"` on `<Editable>` to point at an explicit
  project-relative file, and `Label="..."` to customize the overlay badge.

```razor title="Components/ArticleHeader.razor"
<Editable Model="@((Doc, Sponsor))"
          Context="pair"
          Label="Article + sponsor">
  <ArticleLead Page="@pair.Doc" />
  <SponsorCard Message="@pair.Sponsor" />
</Editable>
```

## Nested regions and zero layout impact

You can nest `<Editable>` components freely — for example, wrapping a whole list section and each card inside it.

```razor title="Components/QuotesSection.razor"
<Editable Model="@Data.Testimonials"
          Context="list"
          Label="Testimonials">
  <section class="testimonials">
    @foreach (var item in list)
    {
      <Editable Model="@item" Context="t">
        <QuoteCard Quote="@t" />
      </Editable>
    }
  </section>
</Editable>
```

In `Development`, `<Editable>` emits HTML comment boundaries (`<!--bevel:edit:start:N-->` and `<!--bevel:edit:end:N-->`)
rather than wrapper `<div>` elements. CSS Grid, Flexbox, `<table>` rows, and `:nth-child` selectors stay untouched. When
you click an inner card, the drawer shows a breadcrumb so you can step up to the outer region in one click.

In `Production` and during static exports (`--bevel-build`), `<Editable>` renders only its child content with zero extra
markup, comments, or scripts, and `bevel-provenance.json` is never emitted or published.

## Keyboard shortcuts

You can move across every editable region on a page without touching the mouse.

| Shortcut | Where it works | What it does |
|----------|----------------|--------------|
| `Alt+Shift+E` | Anywhere | Toggle Edit mode on or off. |
| `j` or `]` | Edit mode (drawer closed) | Jump to and scroll into view the next editable region. |
| `k` or `[` | Edit mode (drawer closed) | Jump to and scroll into view the previous editable region. |
| `Enter` | Edit mode (drawer closed) | Open the highlighted region in the drawer. |
| `Alt+J` / `Alt+ArrowDown` | Anywhere in Edit mode | Jump to the next editable region (works while editing in the drawer). |
| `Alt+K` / `Alt+ArrowUp` | Anywhere in Edit mode | Jump to the previous editable region (works while editing in the drawer). |
| `Cmd+S` / `Ctrl+S` | Drawer open | Save the current file to disk. |
| `Esc` | Drawer open, then Edit mode | First press closes the drawer; second press exits Edit mode. |

## Options

Configure `BevelEditorOptions` when you register the package in `Program.cs`.

```csharp title="Program.cs" nocompile
using Bevel.Editor;

builder.Services.AddBevelEditor(o =>
{
    o.Enabled = true;          // Development only
    o.Ide = EditorIde.Rider;   // VsCode, Rider, Cursor, Zed
    o.MaxFileSizeBytes = 2 * 1024 * 1024;
});
```

Set `Ide` (or a custom non-web `IdeUriTemplate` such as `"vscode://file/{fullPath}:{line}"`) to show an **Open in IDE**
button in the drawer header. It defaults to `EditorIde.None` so absolute file paths are not included in local API
responses unless you opt in.

## Security guardrails

Because Bevel.Editor writes to files on your machine, its endpoints enforce stricter rules than the read-only core dev
tools:

- **Development and non-export only.** No middleware, endpoints, or scripts are registered outside `Development` or
  during `--bevel-build`.
- **Strictly loopback-only.** Editor endpoints always require a loopback peer (`127.0.0.1` / `::1`) and a local `Host`
  header, even when `BevelOptions.DevTools.AllowRemote` is turned on.
- **Same-origin write checks.** Every API request requires `X-Bevel-DevTools: 1`, and `PUT` requests verify same-origin
  `Origin` and `Sec-Fetch-Site` headers.
- **Strict file allowlist.** Only files listed in the Development provenance manifest (or explicitly passed via
  `<Editable File="...">`) inside the project content root can be read or written. Path traversal, symlinks escaping the
  root, `appsettings*.json`, `.env*`, and source/executable extensions (`.cs`, `.razor`, `.csproj`, and similar) are
  always rejected.

## Samples

All three sample sites in the repository include `Bevel.Editor` and `<Editable>` regions:

- `samples/Bevel.SampleBlog`
- `samples/Bevel.Ecommerce`
- `samples/Bevel.Conference`

Browse all 14 sample sites in <xref:community/samples>.

## Troubleshooting

If the **Edit** button or file drawer does not behave as expected, check these common causes:

- **Edit button missing:** confirm you are running in `Development` on `localhost` / `127.0.0.1` (not Production or `--bevel-build`).
- **Region not highlighted:** ensure `<Editable Model="@value">` wraps an object tracked by the Development provenance manifest, or pass `File="Data/..."` explicitly.
- **HTTP `409` on save:** the file changed on disk since you opened it; reload from disk or choose overwrite explicitly.

## Related

- <xref:help/dev-tools>
- <xref:get-started/local-development>
- <xref:recipes/headless-cms>
- <xref:reference/security>
- [Bevel 0.15 and Bevel.Editor: visual editing for static sites](/blog/bevel-015-visual-editing-static-sites/)
- [In-process live reload in .NET](/blog/in-process-live-reload-dotnet/)
- [.NET CMS alternatives and static sites](/blog/dotnet-cms-alternatives-static-sites/)
