---
title: Groups
description: Turn tags, categories, dates and flags into group datasets, generate typed group pages, and write custom groupers.
order: 8
since: "0.1"
---

Put a grouping attribute on a property to generate tag, category, or archive datasets at build time without writing loops.

```csharp title="Data/Posts/BlogPost.cs"
[DataSource("Posts", "./*.md", OrderBy = "Date desc, Title")]
public sealed record BlogPost(
    string Slug,
    string Title,
    [GroupBy("Tags")] string[] Tags,
    [GroupBy("Categories")] string Category,
    [GroupByDate("Archive", GroupPeriod.Month)] DateOnly Date,
    [GroupByFlag("Highlights", "Featured", "More posts")]
    bool Featured);
```

<Screenshot Src="/img/content/groups-fanout-light.png" Dark="/img/content/groups-fanout-dark.png" Alt="Diagram showing three posts tagged dotnet, web, and razor grouped automatically by [GroupBy(nameof(Tags))] into deduplicated collections and archive routes." Caption="[GroupBy] fans source records out into unique, slugified group collections." />

## Map a page per group

Groups hang off the dataset they come from. Map one page per group like any other items:

```csharp title="Program.cs"
app.MapStatic<TagPage>(
    "/tags/{Slug}",
    (ISiteData data) => data.Posts.Tags);
app.MapStatic<CategoryPage>(
    "/categories/{Slug}",
    (ISiteData data) => data.Posts.Categories);
```

Each group has `Text`, `Slug`, `Count`, `Keys`, and `Items`. `Items` are the same instances as `data.Posts`. A page takes the generated type, such as `BlogPostGroups.Tag`. The example below shows the blog sample's tag page as compiled source:

<<< @/samples/Bevel.SampleBlog/Pages/TagPage.razor title="Pages/TagPage.razor"

Notice the `[Parameter] public BlogPostGroups.Tag Tag` declaration at the bottom of the component: `data.Posts` stays a list of posts via the generated `PostsCollection`, which also exposes each group property.

## Link to a group

Use `Links.To(group)`, so slugs and date formats always match. Do not build the URL from the text yourself.

```razor title="Pages/PostPage.razor"
@inject ISiteData Data
@inject ISiteLinks Links

@foreach (var tag in Data.Posts.Tags
    .Where(t => Post.Tags.Contains(t.Text)))
{
    <a href="@Links.To(tag)">#@tag.Text</a>
}

@code {
    [Parameter, EditorRequired]
    public BlogPost Post { get; set; } = default!;
}
```

To go from a post to its category, find the group that holds it:

```razor title="Pages/PostPage.razor"
<a href="@Links.To(
    Data.Posts.Categories.First(c => c.Items.Contains(Post)))">
    @Post.Category
</a>
```

## Pick an attribute

Choose the attribute that matches the property type you are grouping on:

::: tabs
### Text
`[GroupBy("Tags")]` accepts `string`, `string?`, `string[]`, `IReadOnlyList<string>`, `IEnumerable<string>`, or `List<string>`. Default `OrderBy`: `Count desc, Text`.

```csharp title="Data/Posts/BlogPost.cs" nocompile
[GroupBy("Tags")] string[] Tags
// Group: Text = "C#", Slug = "c-sharp", Value = "C#"
```

Text groups trim values, skip empty ones, and merge values with the same slug. The first spelling wins. Spellings that differ only in case or spacing merge silently; different spellings sharing a slug (such as `Node.js` and `Node js`) merge with warning [[BEVEL077]].

### Date
`[GroupByDate("Archive", GroupPeriod.Month)]` accepts `DateOnly`, `DateTime`, `DateTimeOffset`, and nullable forms. `Value` is a `DateOnly` set to the first day of the period. Default `OrderBy`: `Value desc`.

```csharp title="Data/Posts/BlogPost.cs" nocompile
[GroupByDate("Archive", GroupPeriod.Month)] DateOnly Date
// Group: Text = "November 2026", Slug = "2026-11",
//        Value = 2026-11-01
```

- `GroupPeriod` is required: `Year` (`2026`), `Month` (`2026-11`), or `Day` (`2026-11-25`).
- Default text is formatted in the invariant culture; `Format` overrides only the text.
- `DateTime` and `DateTimeOffset` use the date as written with no time-zone conversion.

### Flag
`[GroupByFlag("Highlights", "Featured", "More posts")]` accepts `bool` or `bool?`. The text labels for `true` and `false` default to `"Yes"` and `"No"`. Default `OrderBy`: `Value desc`. Null values are skipped.

```csharp title="Data/Posts/BlogPost.cs" nocompile
[GroupByFlag("Highlights", "Featured", "More posts")]
bool Featured
// Group: Text = "Featured", Slug = "featured", Value = true
```

### Custom
`[GroupBy<TGrouper>("ReadingTimes")]` accepts whatever `TGrouper` accepts. Default `OrderBy` sorts by `Value` when it implements `IComparable`, or `Count desc, Text` otherwise.

```csharp title="Data/Posts/BlogPost.cs" nocompile
[GroupBy<ReadingTimeGrouper>("ReadingTimes")]
int ReadingMinutes
```

See [custom groupers](#custom-groupers) below for the full implementation.
:::

Numbers, enums and other types need a custom grouper. A property of the wrong type for its attribute fails the build and names the attribute to use.

## Options shared by all attributes

- `TypeName`: the generated type name. Defaults to the singular of the name (`Tags` becomes `Tag`, `Categories` becomes `Category`, `Archive` stays `Archive`).
- `Key`: the member that identifies an item. Defaults to `Slug`, then `Id`. Keys must be unique in the parent, ignoring case.
- `Source`: the parent dataset. Only needed when the item type belongs to several datasets.
- `OrderBy`: `Text`, `Slug`, `Value` and `Count`, each with an optional `asc` or `desc`.

A member declares its grouping attribute in one place: on the property, or on constructor parameters. A positional record declares it on the parameter. If a member has the attribute on both, or on several constructors with different options, the build fails with [[BEVEL076]]. The same attribute repeated identically on several constructors counts once. `[Reference]` follows the same rule ([[BEVEL078]]).

## What gets generated

For a `BlogPost` dataset named `Posts` with `Tags` and `Categories` groups:

```csharp title="Generated (simplified)" nocompile
public static partial class BlogPostGroups
{
    public sealed partial record Tag : Group<BlogPost, string>;
    public sealed partial record Category : Group<BlogPost, string>;
}

public sealed partial class PostsCollection
    : IReadOnlyList<BlogPost>
{
    public IReadOnlyList<BlogPostGroups.Tag> Tags { get; }
    public IReadOnlyList<BlogPostGroups.Category> Categories
        { get; }
}

public partial interface ISiteData
{
    PostsCollection Posts { get; }
}
```

`Group<TItem>` has `Text`, `Slug`, `Keys`, `Items`, and `Count`. `Group<TItem, TValue>` adds a typed `Value`. The snapshot stores keys and values only. `Items` are linked to the instances in the parent list when the group is first used. Each group is read on first access.

The data graph names a group dataset `Posts.Tags`. A loader that needs it declares `[DependsOn("Posts.Tags")]` and reads `context.Get<IReadOnlyList<Group<BlogPost>>>("Posts.Tags")`.

## Slugs

`BevelSlug.Slugify` keeps letters and digits, removes accents and turns every other run of characters into one dash. It spells out `#` (`sharp`), `+` (`plus`) and `&` (`and`) so names stay distinct: `C#` becomes `c-sharp`, `C++` becomes `c-plus-plus`, `R&D` becomes `r-and-d`, and `ASP.NET Core` becomes `asp-net-core`. Text with no letters or digits becomes `item`.

## Custom groupers

For custom grouping rules, write a grouper that returns zero or more keys for a value:

```csharp title="IGrouper.cs" nocompile
public interface IGrouper<in TValue, TGroupValue>
{
    IEnumerable<GroupKey<TGroupValue>> GetGroups(TValue value);
}

public readonly record struct GroupKey<TGroupValue>(
    TGroupValue Value,
    string Text,
    string? Slug = null);
```

```csharp title="Data/Posts/ReadingTimeGrouper.cs"
public enum ReadingTime { Quick, Long }

public sealed class ReadingTimeGrouper : IGrouper<int, ReadingTime>
{
    public IEnumerable<GroupKey<ReadingTime>> GetGroups(int minutes)
    {
        var size = minutes <= 3
            ? ReadingTime.Quick
            : ReadingTime.Long;
        yield return new(
            size,
            size == ReadingTime.Quick
                ? "Quick reads"
                : "Long reads");
    }
}

public sealed record BlogPost(
    string Slug,
    [GroupBy<ReadingTimeGrouper>("ReadingTimes")]
    int ReadingMinutes);
```

- Return zero keys to leave a value ungrouped, or several to put it in several groups. For a collection property, `GetGroups` runs once per element. Null values are never passed in.
- `Slug` defaults to the slug of `Text`. Keys with the same slug merge, and the first `Text` and `Value` win. Two different values with one slug, or an empty `Text`, fail the build.
- A grouper that implements `IDisposable` or `IAsyncDisposable` is disposed after grouping, even when grouping fails.
- Bevel creates one grouper per attribute with the <xref:content/loaders#build-time-services>, so constructor dependencies come from your `IBevelDataStartup`. The type must be declared under `Data/` or in a referenced package.

## Naming rules

Group names become properties on the parent collection, so they must be unique and avoid `Count`, `Item`, `GetEnumerator`, and `object` member names. Generated types `<Item>Groups` and `<Dataset>Collection` must not collide with `ISiteData`, `SiteData`, or your own types.

## Related

- <xref:content/references>
- <xref:content/loaders>
