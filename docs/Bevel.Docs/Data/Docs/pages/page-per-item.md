---
title: Render one page per item
description: Map a route with a token and an items delegate, and Bevel renders one page for each item in your data.
order: 3
since: "0.1"
---

One route can produce many pages. Put a token in the pattern and Bevel renders the page once for each item in your data.


```csharp title="Program.cs"
app.MapStatic<PostPage>(
    "/posts/{Slug}",
    (ISiteData data) => data.Posts);
```

`{Slug}` is filled from each item's `Slug` property. Bevel renders one page per item.

<<< @/samples/Bevel.Conference/Program.cs#session-route

::: steps
### Add a token to the route
Put a token such as `{Slug}` in the route. It must match a property on the item.

### Return the items
Pass a delegate that returns a collection. The delegate can inject services and a `CancellationToken`, and can run asynchronously. An empty collection produces zero pages for that route without failing the build.

### Receive the item in the page
Declare a typed `[Parameter]`:

```razor title="Pages/PostPage.razor"
@code {
    [Parameter, EditorRequired]
    public BlogPost Post { get; set; } = default!;
}
```
:::

Here is the body of `SessionPage.razor` from the conference sample:

<<< @/samples/Bevel.Conference/Pages/SessionPage.razor#session-page

## When a page has several parameters

If more than one parameter could accept the item type, mark the mapped one with `[Model]` (exactly one per page):

```razor title="Pages/PostPage.razor"
@code {
    [Parameter, Model, EditorRequired]
    public BlogPost Post { get; set; } = default!;

    [Parameter]
    public BlogPost? Featured { get; set; }
}
```

## Format tokens and walk properties

You can format values with standard .NET format strings and walk nested properties inside route tokens:

```csharp title="Program.cs" nocompile
app.MapStatic<ArchivePostPage>(
    "/blog/{Date:yyyy}/{Author.Handle}/{Slug}",
    (ISiteData data) => data.Posts);
```

A format that produces a `/`, such as `{Date:yyyy/MM}`, is rejected in a single token — split it into separate tokens (`{Year}/{Month}`). In Development, Bevel logs one line per mapping at startup.

## Fix routing errors

Mapping mistakes fail immediately at the `MapStatic` call, while link mistakes fail during export:

| Error | Cause / Fix |
| --- | --- |
| `items delegate returns string...` | Delegate must return a collection, not a single item. |
| `no [Parameter] that can receive a TagInfo` | Add a typed `[Parameter]` (or mark `[Model]` if ambiguous). |
| `route token '{Nope}' does not match...` | Fix the token name to match a property on the item. |
| Missing token on per-item route | Add a token such as `/posts/{Slug}`. |
| No mapping renders the type | Add a `MapStatic<TPage>` for that type. |
| Two mappings render the type | Disambiguate with `Links.To<TPage>(item)`. |
| `No page '/posts/nope' exists` | Fix the slug or ensure the item is not filtered out. |

## Slugs must be safe file names

Route segments are URL-decoded and checked. `..`, empty segments, separators, `:`, `*`, `?`, and Windows device names (`con`, `nul`, `com1`) are rejected. Two routes differing only by case (`/Foo` and `/foo`) collide on case-insensitive hosts — add `[Unique(IgnoreCase = true)]` on slugs to catch this at build time.

## Related

- <xref:pages/paging>
- <xref:pages/links>
- <xref:content/groups>
