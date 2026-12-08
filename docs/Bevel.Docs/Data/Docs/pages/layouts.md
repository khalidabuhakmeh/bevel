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

## Related

- <xref:BevelOptions.DefaultLayout>
- <xref:pages/links>
