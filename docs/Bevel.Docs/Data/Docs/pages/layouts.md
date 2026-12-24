---
title: Share a layout across pages
description: Wrap every Bevel page in one layout component with @layout, a default layout option, or @layout in _Imports.razor.
order: 2
since: "0.1"
---

A layout holds the HTML every page shares: the head, the header and the footer. Set it once instead of repeating it on each page.


```razor title="Pages/SchedulePage.razor" nocompile
@layout MainLayout

<h1>Schedule</h1>
```

A layout is a Razor component that inherits `LayoutComponentBase` and renders `@Body`. Bevel wraps the page in it.

<Screenshot Src="/img/pages/layout-composition-light.png" Dark="/img/pages/layout-composition-dark.png" Alt="Nested box diagram showing MainLayout.razor owning the HTML shell and SectionOutlet head region while wrapping PostPage.razor inside @Body, alongside site default, per-folder, and per-page layout options." Caption="MainLayout.razor provides the HTML shell and shared chrome while pages render inside @Body." />

## Write the layout

Your layout renders the whole HTML document, because Bevel writes a page exactly as it renders.

<<< @/samples/Bevel.Conference/Components/MainLayout.razor

Bevel adds `<!DOCTYPE html>` when the output starts with `<html` and has none. Turn it off in `AddBevel` if you emit your own preamble:

```csharp title="Program.cs" nocompile
builder.AddBevel(options =>
{
    options.PrependDoctype = false;
});
```

## Choose how pages get the layout

Apply one layout globally, per page, or per folder:

::: tabs
### One layout for every page
Set a default once. Pages without `@layout` use it.

```csharp title="Program.cs" nocompile
using Bevel;
using MyApp.Components;

var builder = WebApplication.CreateBuilder(args);
builder.AddBevel(options =>
{
    options.DefaultLayout = typeof(MainLayout);
});
```

### Per page
Add `@layout` to the top of each page, as the samples do.

```razor title="Pages/AboutPage.razor" nocompile
@layout MainLayout

<h1>About</h1>
```

### Per folder
Put `@layout` in a `_Imports.razor` file. Razor applies it to every component in that folder and below.

```razor title="Pages/_Imports.razor" nocompile
@layout MainLayout
```

```tree
Components/
└── MainLayout.razor
Pages/
├── _Imports.razor     <- @layout applies here
├── AboutPage.razor
└── SchedulePage.razor
```
:::

A page-level `@layout` wins over `DefaultLayout`. To render one page with no layout at all, add `[NoLayout]`. It beats `DefaultLayout` and any `@layout`, including one from `_Imports.razor`.

```razor title="Pages/PrintPage.razor" nocompile
@attribute [NoLayout]

<h1>Printable page</h1>
```

## Put per-page content in the head

Pages cannot edit the layout's `<head>` directly. Use Blazor's matching `SectionName` contract: declare `<SectionOutlet SectionName="head"/>` once inside the layout, and fill it with `<SectionContent SectionName="head">` on each page:

<<< @/samples/Bevel.Conference/Components/MainLayout.razor#pages-head-outlet title="Components/MainLayout.razor"

<<< @/samples/Bevel.SampleBlog/Pages/HomePage.razor#pages-head-content title="Pages/HomePage.razor"

The sections namespace must be imported once, in `_Imports.razor`:

<<< @/samples/Bevel.Conference/_Imports.razor title="_Imports.razor"

## Use data and links in a layout

The layout above injects `ISiteData` and `ISiteLinks` like any page. The layout uses `Links.Asset` for CSS and `Links.To` and `Links.Route` for navigation, so URLs follow your <xref:BevelOptions.PathBase>.

> [!TIP]
> A layout cannot receive the page's mapped record as a parameter. If a layout needs the page's item, wrap the page content in a shared component that takes it as a parameter (or read `IBevelPageContext.Item`).

## Know which page is rendering

Inject `IBevelPageContext` in a layout or page to read the current page. Bevel populates `IBevelPageContext` before the layout renders, in live requests and during export, so the first render is already correct and you do not need `StateHasChanged`.

```razor title="Components/MainLayout.razor"
@inject IBevelPageContext Page
@inject ISiteLinks Links

<nav>
  <a href="@Links.Route("/")"
     aria-current="@Current("/")">Home</a>
  <a href="@Links.Route("/guides")"
     aria-current="@Current("/guides", prefix: true)">Guides</a>
</nav>

@code {
    private string? Current(string path, bool prefix = false) =>
        Page.IsActive(path, prefix) ? "page" : null;
}
```

| Member | Value |
| --- | --- |
| `Route` | The site-relative route without the path base, such as `/guides/intro`. On a re-executed 404 it is the error page route, for example `/404.html`. |
| `AbsoluteUrl` | The page's absolute URL, or `null` when <xref:BevelOptions.SiteUrl> is not set. |
| `Item` | The mapped item, the `BevelPagedResult<T>` slice for paged pages, or `null`. |
| `PageType` | The component being rendered as the page. |
| `IsActive(path, prefix)` | Whether `path` is the current page. |

`IsActive` accepts output from `Links.To` and `Links.Route`. It ignores `PathBase`, query strings, fragments, trailing slashes, and `.html`/`index.html` aliases, and compares case-insensitively. Absolute URLs match only on the <xref:BevelOptions.SiteUrl> origin:

| Current route | Call | Match? |
| --- | --- | --- |
| `/` | `IsActive("/", prefix: true)` | Yes (root matches `/` only) |
| `/guides/intro` | `IsActive("/", prefix: true)` | No |
| `/guides/intro` | `IsActive("/guides", prefix: true)` | Yes |
| `/guides-old` | `IsActive("/guides", prefix: true)` | No |
| `/guides/intro` | `IsActive("/guides/intro/")` | Yes |

## Related

- <xref:BevelOptions.DefaultLayout>
- <xref:pages/links>
