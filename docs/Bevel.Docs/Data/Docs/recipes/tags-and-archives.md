---
title: Tags and archives
description: Turn tags, categories and publish dates into group datasets, then add a page for each tag, category and month.
order: 4
since: "0.1"
---

Add tag pages, category pages and monthly archives to a blog. The record below declares the groups, and the route that
follows makes a page for each.

```csharp title="Data/Posts/BlogPost.cs"
public sealed record BlogPost(
    string Slug,
    [GroupByDate("Archive", GroupPeriod.Month)] DateOnly Date,
    [GroupBy("Tags")] string[] Tags,
    [GroupBy("Categories")] string Category);
```

```csharp title="Program.cs"
app.MapStatic<TagPage>(
    "/tags/{Slug}",
    (ISiteData data) => data.Posts.Tags);
```

You put a group attribute on a member. Bevel builds a dataset of groups from it, so `data.Posts.Tags` is a list you can
route and loop over.

::: steps

### Add group attributes

Pick one attribute per member. `[GroupBy]` is for text, including arrays. `[GroupByDate]` makes a group per year, month
or day. `[GroupByFlag]` splits on `bool`. The full list is in <xref:reference/attributes#group-attributes>.

The sample blog does this on its post record:

<<< @/samples/Bevel.SampleBlog/Data/Posts/BlogPost.cs#post-record {6-7,9-10}

### Map a page for each group

A group is like any other item. Map it to a page.

<<< @/samples/Bevel.SampleBlog/Program.cs#routes {12-14}

The slug is the route token. Tags use a slug of the text (`ASP.NET Core` becomes `asp-net-core`, `C#` becomes
`c-sharp`). Months use `2026-11`.

### Write the page

The page parameter is the generated group type (`BlogPostGroups.Tag`). Its `Items` are the posts in the group, and `Text` and `Count` are ready to render:

```razor title="Pages/TagPage.razor"
<h1>#@Tag.Text</h1>
<p>
  @Tag.Count @(Tag.Count == 1 ? "post" : "posts") with this tag.
</p>
@foreach (var post in Tag.Items)
{
  <PostCard Post="post" />
}

@code {
  [Parameter] [EditorRequired]
  public BlogPostGroups.Tag Tag { get; set; } = default!;
}
```

:::

## What Bevel generates

For each group attribute, Bevel generates a `public sealed partial record` in a static `<Item>Groups` class. `Tags` on
`BlogPost` becomes `BlogPostGroups.Tag`. Each group has `Text`, `Slug`, `Value`, `Count` and `Items`.

| Attribute                                     | `data.Posts.…` | Slug example |
|-----------------------------------------------|----------------|--------------|
| `[GroupBy("Tags")]`                           | `Tags`         | `aspnetcore` |
| `[GroupBy("Categories")]`                     | `Categories`   | `guides`     |
| `[GroupByDate("Archive", GroupPeriod.Month)]` | `Archive`      | `2026-11`    |

By default, text groups sort by `Count desc, Text`. Date groups sort by `Value desc`, newest first. Change it with
`OrderBy = "Text"` on the attribute.

## Link to a group from a post

A post knows its tags as text. The group page needs the group object to build a link. The sample builds one slug-keyed
index once and asks it, so a card does not scan every group:

```csharp title="Services/PostTaxonomy.cs" nocompile
public interface IPostTaxonomy
{
    BlogPostGroups.Archive ArchiveOf(BlogPost post);
    BlogPostGroups.Category CategoryOf(BlogPost post);
    IReadOnlyList<BlogPostGroups.Tag> TagsOf(BlogPost post);
}

public sealed class PostTaxonomy(ISiteData data) : IPostTaxonomy
{
    private readonly Dictionary<string, BlogPostGroups.Category>
        _categories = data.Posts.Categories
            .ToDictionary(c => c.Slug, StringComparer.Ordinal);

    private readonly Dictionary<string, BlogPostGroups.Tag>
        _tags = data.Posts.Tags
            .ToDictionary(t => t.Slug, StringComparer.Ordinal);

    private readonly Dictionary<DateOnly, BlogPostGroups.Archive>
        _archives = data.Posts.Archive
            .ToDictionary(a => a.Value);

    public BlogPostGroups.Archive ArchiveOf(BlogPost post)
        => _archives[new DateOnly(
            post.Date.Year, post.Date.Month, 1)];

    public BlogPostGroups.Category CategoryOf(BlogPost post)
        => _categories[BevelSlug.Slugify(post.Category)];

    public IReadOnlyList<BlogPostGroups.Tag> TagsOf(BlogPost post)
        => post.Tags
            .Select(t => _tags[BevelSlug.Slugify(t)])
            .ToList();
}
```

Then a link is `Links.To(Taxonomy.CategoryOf(Post))`. The class lives in `Services/`, not `Data/`, because it uses the
generated `ISiteData`, which the prebuild cannot see.

> [!TIP]
> Groups that differ only in spelling (`Node.js` and `Node js`) merge into one group and raise a warning, [[BEVEL077]].
> Pick one spelling in your posts.

## Related

- <xref:reference/attributes#group-attributes>
- <xref:recipes/blog>
- <xref:recipes/search-index>
