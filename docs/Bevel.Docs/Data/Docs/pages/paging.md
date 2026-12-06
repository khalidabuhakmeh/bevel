---
title: Split a list into pages
description: Use MapStaticPaged to split a list over several pages, with page 1 at the root and links to the neighbors.
order: 3
since: "0.1"
---

A long list should not be one long page. `MapStaticPaged` splits it into numbered pages and gives each one links to its neighbors.


<<< @/samples/Bevel.SampleBlog/Program.cs#pages-paged-route title="Program.cs"

With `mapFirstPageAtRoot: true`, page 1 lives at `/` and the rest at `/page/2`, `/page/3`.

::: steps
### Map the list
Call `MapStaticPaged<TPage>` with a route that has a `{PageNumber}` token, the items, and a `pageSize`.

### Receive a paged result
Your page takes a `BevelPagedResult<T>`: `Items`, `PageNumber`, `TotalPages`, `PreviousPage` and `NextPage`.

### Link to the neighbors
Pass the page number to `Links.To<TPage>`. The sample's home page declares the parameter and renders the links:

```razor title="Pages/HomePage.razor" nocompile
@inject ISiteLinks Links

@* ...render Page.Items here... *@

@code {
  [Parameter] [EditorRequired]
  public BevelPagedResult<BlogPost> Page { get; set; } = default!;
}
```

<<< @/samples/Bevel.SampleBlog/Pages/HomePage.razor#pages-pager title="Pages/HomePage.razor (pager)"
:::

<<< @/docs/Bevel.Docs/Snippets/pages.md#generic-in-attribute render

## Rules for paged mappings

- `mapFirstPageAtRoot: true` makes page 1 live at the root route in the export, in links and in the live app. `/page/1` answers `301`.
- `ISiteLinks` never blocks on async item delegates. During an export, `Links.To<PostPage>(new { Slug = "x" })` is checked against the routes already expanded. In live requests it is bound but not checked.

> [!NOTE]
> **Why it works this way.** Bevel expands every mapping before it renders, so an export can tell you about a bad link before it writes a file.

## Related

- <xref:pages/page-per-item>
- <xref:pages/links>
