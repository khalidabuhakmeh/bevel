---
title: Split a list into pages
description: Use MapStaticPaged to split a list over several pages, with page 1 at the root and links to the neighbours.
order: 3
since: "0.1"
---

```csharp title="Program.cs"
app.MapStaticPaged<HomePage>(
    "/page/{PageNumber}",
    (ISiteData data) => data.Posts,
    pageSize: 3,
    mapFirstPageAtRoot: true);
```

With `mapFirstPageAtRoot: true`, page 1 lives at `/` and the rest at `/page/2`, `/page/3`.

::: steps
### Map the list
Call `MapStaticPaged<TPage>` with a route that has a `{PageNumber}` token, the items, and a `pageSize`.

### Receive a paged result
Your page takes a `BevelPagedResult<T>`. It has `Items`, `PageNumber`, `TotalPages`, `PreviousPage` and `NextPage`.

### Link to the neighbours
Pass the page number to `Links.To<TPage>`.

```razor title="Pages/HomePage.razor"
@inject ISiteLinks Links

@foreach (var post in Page.Items) { <PostCard Post="post" /> }
@if (Page.PreviousPage is { } previous)
{
    <a rel="prev"
       href="@(Links.To<HomePage>(new { PageNumber = previous }))">
      Newer posts
    </a>
}
@if (Page.NextPage is { } next)
{
    <a rel="next"
       href="@(Links.To<HomePage>(new { PageNumber = next }))">
      Older posts
    </a>
}

@code {
    [Parameter, EditorRequired]
    public BevelPagedResult<BlogPost> Page { get; set; } = default!;
}
```
:::

> [!WARNING]
> In an HTML attribute, write `href="@(Links.To<HomePage>())"` with parentheses when you call `To<TPage>()` with no arguments. See <xref:pages/links#fix-error-cs8974>.

## Rules for paged mappings

- `mapFirstPageAtRoot: true` makes page 1 live at the root route in the export, in links and in the live app. `/page/1` answers `301`.
- `ISiteLinks` never blocks on async item delegates. During an export, `Links.To<PostPage>(new { Slug = "x" })` is checked against the routes already expanded. In live requests it is bound but not checked.

> [!NOTE]
> **Why it works this way.** Bevel expands every mapping before it renders, so an export can tell you about a bad link before it writes a file.

## Related

- <xref:pages/page-per-item>
- <xref:pages/links>
