---
title: Share a layout across pages
description: Wrap every Bevel page in one layout component with @layout, a default layout option, or @layout in _Imports.razor.
order: 4
since: "0.1"
---

```razor title="Pages/SchedulePage.razor"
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

```csharp title="Program.cs"
builder.AddBevel(options =>
    options.DefaultLayout = typeof(MainLayout));
```

== Per page
Add `@layout` to the top of each page, as the samples do.

```razor
@layout MainLayout
```

== Per folder
Put `@layout` in a `_Imports.razor` file. Razor applies it to every component in that folder and below.

```razor title="Pages/_Imports.razor"
@layout MainLayout
```
:::

A page-level `@layout` wins over `DefaultLayout`. To render one page with no layout at all, add `@attribute [NoLayout]`. It beats `DefaultLayout` and any `@layout`, including one from `_Imports.razor`.

## Put per-page content in the head

Pages cannot edit the layout's `<head>` directly. Use a section. The layout declares an outlet and each page fills it.

```razor title="MainLayout.razor"
<head>
  <SectionOutlet SectionName="head"/>
</head>
```

```razor title="Pages/SchedulePage.razor"
<SectionContent SectionName="head">
  <title>Schedule — @Data.Site.Title</title>
</SectionContent>
```

Add `@using Microsoft.AspNetCore.Components.Sections` to `_Imports.razor`.

## Use data and links in a layout

Inject `ISiteData` and `ISiteLinks` in the layout, as any page does. Use `Links.Asset` for your CSS, and `Links.To` and `Links.Route` for navigation, so URLs follow your <xref:BevelOptions.PathBase>.

> [!NOTE]
> **Why it works this way.** A layout cannot receive the page's record. If your layout needs the page's data, wrap the content in a component that takes it as a parameter. This docs site does that with `DocsLayout`.

## Related

- <xref:BevelOptions.DefaultLayout>
- <xref:pages/links>
