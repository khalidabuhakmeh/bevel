---
title: Split a list into pages
description: Use MapStaticPaged to split a list over several pages, with page 1 at the root and links to the neighbors.
order: 5
since: "0.1"
---

A long list should not be one long page. `MapStaticPaged` splits it into numbered pages and gives each one links to its
neighbors.

<<< @/samples/Bevel.SampleBlog/Program.cs#pages-paged-route title="Program.cs"

With `mapFirstPageAtRoot: true`, page 1 lives at `/` and the rest at `/page/2`, `/page/3`.

::: steps

### Map the list

Call `MapStaticPaged<TPage>` with a route that has a `{PageNumber}` token, the items, and a `pageSize`.

### Receive a paged result

Your page takes a `BevelPagedResult<T>` with `Items`, `PageNumber`, `TotalPages`, `PreviousPage`, and `NextPage`:

```razor title="Pages/HomePage.razor" nocompile
@inject ISiteLinks Links

@foreach (var post in Page.Items)
{
  <article>
    <h2><a href="@Links.To(post)">@post.Title</a></h2>
  </article>
}

@code {
  [Parameter] [EditorRequired]
  public BevelPagedResult<BlogPost> Page { get; set; } = default!;
}
```

### Link to the neighbors

Pass the page number to `Links.To<TPage>` using the pager markup from the sample blog:

<<< @/samples/Bevel.SampleBlog/Pages/HomePage.razor#pages-pager title="Pages/HomePage.razor (pager)"
:::

Watch out for generic calls inside HTML attributes:

<<< @/docs/Bevel.Docs/Snippets/pages.md#generic-in-attribute render

<Screenshot Src="/img/pages/pagination-map-light.png" Dark="/img/pages/pagination-map-dark.png" Alt="Diagram splitting 25 posts at page size 10 into dist/blog/index.html, dist/blog/page/2/index.html, and dist/blog/page/3/index.html with previous and next links." Caption="Paged routes put page 1 at the index URL and later slices under /page/n/." />

## Rules for paged mappings

- `mapFirstPageAtRoot: true` puts page 1 at `/` in the export, links, and live app; `/page/1` returns `301` to `/`. With `mapFirstPageAtRoot: false`, page 1 stays at `/page/1`.
- An empty list produces zero pages for the paged route without failing the build.
- `ISiteLinks` never blocks on async item delegates during link generation.

## Related

- <xref:pages/page-per-item>
- <xref:pages/links>
