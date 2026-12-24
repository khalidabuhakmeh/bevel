---
title: Development
description: Use search under dotnet watch with the last built Pagefind index, see why it can be stale, and refresh it with one command.
order: 1
since: "0.7"
---

Search results come from the exported site, so under `dotnet watch` they can lag behind your edits. One command rebuilds the preview index.


```bash title="Terminal"
dotnet run -- --bevel-build --bevel-out obj/bevel/site-preview
```

Run this when you want fresh search results while you work. Then start your site as usual with `dotnet watch`.

<Screenshot Src="/img/dev-tools/toolbar-search-index-light.png" Dark="/img/dev-tools/toolbar-search-index-dark.png" Alt="Dev toolbar Search index panel displaying index folder, build timestamp, age, Pagefind version, and indexed page count." Caption="The Search index dev panel reports freshness and page counts from the last export." />

## How the dev index works

Pagefind indexes exported HTML, and `dotnet watch` does not export. So in the Development environment Bevel serves the **last index it built** instead.

- After every successful export, Bevel copies the index to `obj/bevel/pagefind-dev`. Next to it, it writes `obj/bevel/pagefind-dev.json` with the build time and Pagefind version.
- `dotnet watch` serves that folder under `{PathBase}/pagefind/`. With a path base of `/bevel`, that is `/bevel/pagefind/`. The index is never served at a bare `/pagefind/` when a path base is set.
- The first request logs [[BEVEL116]] once, with the age of the index.
- The index does not follow your edits. Search shows what the site looked like at the last export.

`obj/` is ignored by the default `.gitignore`, so the dev index is never committed. If your project ignores `obj/` differently, ignore `obj/bevel/` yourself.

## Refresh the index

Run the preview export command at the top of this page whenever you want fresh results under `dotnet watch`. There is no MSBuild target for this; the throwaway output directory leaves your real export untouched.

## When no index exists

If you never exported, the index files return 404. `<PagefindSearch />` then shows its `UnavailableMessage`, "Search is available on the published site." by default. A 404 search index is expected on a fresh clone.

## In dev tools

<Since Version="0.7" />

The dev tools toolbar has a **Search index** badge. Open it to see whether the development index is present, where it is, when it was built, how old it is, the Pagefind version, whether the binary is pinned and how many pages it holds. The panel reads the same last-export snapshot, so it can be stale. The panel id is `pagefind.index`. See <xref:help/dev-tools>.

## Where it never runs

The dev index is only served in Development, and never during an export or in Production. Your exported site always uses the index that Pagefind wrote into the output folder.

## Settings

```csharp title="Program.cs"
using Bevel.Pagefind;

builder.Services.AddBevelPagefind(o =>
{
    o.ServeDevIndex = false;                         // no dev index
    o.DevIndexDirectory = "obj/bevel/pagefind-dev";  // the default
});
```

| Option | Effect |
| --- | --- |
| `ServeDevIndex` | `false` turns off serving the dev index. Search then shows the unavailable message under `dotnet watch`. |
| `DevIndexDirectory` | Where the copy is kept, relative to the content root. It must stay inside the content root, or Bevel logs a warning and does not keep a copy. |

Failing to keep the copy never fails an export. Bevel logs a warning and moves on.

## Related

- <xref:extensions/bevel-pagefind/options>
- <xref:extensions/bevel-pagefind/troubleshooting>
