# Bevel.Editor

Local-only data editor add-on for [Bevel](https://github.com/khalidabuhakmeh/bevel).

Wrap Razor components in `<Editable Model="@item">` to highlight data-backed regions from the Bevel development toolbar and edit the underlying Markdown, YAML, JSON, XML, or other source files in a docked drawer.

## Setup

```csharp
builder.Services.AddBevel();
builder.Services.AddBevelEditor();
```

In your Razor components:

```razor
@using Bevel.Editor

<Editable Model="@item" Context="t">
    <TestimonialCard Testimonial="@t" />
</Editable>
```

Run locally with `dotnet watch` (or `dotnet run`). Click **Edit** in the Bevel dev bar (or press `Alt+Shift+E`) to outline editable regions, then click any region to open its source file in the drawer.

## Safety guarantees

- Active **only** in the `Development` environment, never during `--bevel-build` static exports or in `Production`.
- Production and exported HTML emit **zero** wrapper markup or comments.
- Strictly **loopback-only** (ignores `DevTools.AllowRemote`), `Host`/`Origin` validated, and restricted to files present in the Development prebuild provenance manifest or explicitly declared via `<Editable File="...">`.
- Pre-save syntax validation catches broken JSON, YAML, Markdown frontmatter, and XML before writing to disk, and SHA-256 ETag checks prevent clobbering concurrent IDE edits.
