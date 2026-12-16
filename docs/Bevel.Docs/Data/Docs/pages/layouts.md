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

## Write the layout

Your layout renders the whole HTML document, because Bevel writes a page exactly as it renders.

<<< @/samples/Bevel.Conference/Components/MainLayout.razor

Bevel adds `<!DOCTYPE html>` when the output starts with `<html` and has none. Set `PrependDoctype = false` to turn this off.

## Choose how pages get the layout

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

== Per page
Add `@layout` to the top of each page, as the samples do.

```razor title="Pages/AboutPage.razor" nocompile
@layout MainLayout

<h1>About</h1>
```

== Per folder
Put `@layout` in a `_Imports.razor` file. Razor applies it to every component in that folder and below.

```razor title="Pages/_Imports.razor" nocompile
@layout MainLayout
```

```text title="Project layout"
Components/
  MainLayout.razor
Pages/
  _Imports.razor     <- @layout applies to every page here
  AboutPage.razor
  SchedulePage.razor
```
:::

A page-level `@layout` wins over `DefaultLayout`. To render one page with no layout at all, add `[NoLayout]`. It beats `DefaultLayout` and any `@layout`, including one from `_Imports.razor`.

```razor title="Pages/PrintPage.razor" nocompile
@attribute [NoLayout]

<h1>Printable page</h1>
```

## Put per-page content in the head

Pages cannot edit the layout's `<head>` directly. Use a section. The layout declares an outlet and each page fills it.

<<< @/samples/Bevel.Conference/Components/MainLayout.razor#pages-head-outlet title="Components/MainLayout.razor"

<<< @/samples/Bevel.SampleBlog/Pages/HomePage.razor#pages-head-content title="Pages/HomePage.razor"

The sections namespace must be imported once, in `_Imports.razor`:

<<< @/samples/Bevel.Conference/_Imports.razor title="_Imports.razor"

## Use data and links in a layout

The layout above injects `ISiteData` and `ISiteLinks` like any page. It uses `Links.Asset` for CSS and `Links.To` and `Links.Route` for navigation, so URLs follow your <xref:BevelOptions.PathBase>.

> [!NOTE]
> **Why it works this way.** A layout cannot receive the page's record. If your layout needs the page's data, wrap the content in a component that takes it as a parameter. This docs site does that with `DocsLayout`.

## Know which page is rendering

Inject `IBevelPageContext` in a layout or page to read the current page. It is filled in before the layout renders, in live requests and during export, so the first render is already correct and you do not need `StateHasChanged`.

```razor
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

`IsActive` accepts the output of `Links.To` and `Links.Route`: it ignores the path base, query, fragment, trailing slash, and `.html` or `/index.html` aliases, and compares case-insensitively. Absolute URLs match only on the <xref:BevelOptions.SiteUrl> origin. With `prefix: true`, `/guides` matches `/guides/intro` but not `/guides-old`. The root `/` only ever matches the home page, even with `prefix: true`.

## Related

- <xref:BevelOptions.DefaultLayout>
- <xref:pages/links>
