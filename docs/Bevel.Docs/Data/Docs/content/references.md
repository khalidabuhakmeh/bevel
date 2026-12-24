---
title: References
description: Link a member to an item in another dataset by key, with the target resolved to the same instance at build time.
order: 7
since: "0.1"
---

A reference connects one dataset to an item in another, such as a post to its author. Bevel automatically loads the target dataset first and resolves `post.Author` to the exact same `Author` instance in `Data.Authors`.

```csharp title="Data/Authors/Author.cs"
[DataSource("Authors", "./authors.json")]
public sealed record Author(string Id, string Name);
```

```json title="Data/Authors/authors.json"
[
  { "id": "ada", "name": "Ada Okafor" }
]
```

```csharp title="Data/Posts/BlogPost.cs"
[DataSource("Posts", "./*.md")]
public sealed record BlogPost(
    string Slug,
    string Title,
    [Reference("Authors")] Author Author);
```

```markdown title="Data/Posts/hello.md"
---
title: Hello
authorId: ada
---
```

References work on Markdown, JSON, and YAML datasets.

<Screenshot Src="/img/content/references-resolution-light.png" Dark="/img/content/references-resolution-dark.png" Alt="Three-stage diagram showing a speaker ID in session.yaml resolved via [Reference(&quot;Speakers&quot;)] into a typed session.Speaker object and Links.To URL in Razor." Caption="[Reference] validates foreign IDs at build time and resolves typed object links." />

## Options

Customize how keys are read and validated with `From`, `Key`, and `Required`:

| Option | Default | Effect |
| --- | --- | --- |
| `From` | `{member}Id`, then `{member}` | Source key name in your file (for example `writer`). |
| `Key` | `Id` | Target property to match, compared as a string ignoring case (`1` matches `"1"`). |
| `Required` | `true` | When `false`, missing keys bind as `null` on a nullable property. |

```csharp title="Data/Posts/BlogPost.cs"
[DataSource("Posts", "./*.md")]
public sealed record BlogPost(
    string Slug,
    string Title,
    [Reference("Authors", From = "writer", Key = "Handle")]
    Author Author,
    [Reference("Authors", From = "reviewer", Required = false)]
    Author? Reviewer = null,
    [Reference("Authors", From = "coAuthorIds")]
    IReadOnlyList<Author>? CoAuthors = null);
```

The snapshot stores only the keys, so single and list references always point at the exact instances in `Data.Authors`.

## Related items in the same dataset

A dataset cannot reference itself (`[Reference("Posts")]` on a `Posts` item type) because items would need to exist before they are built. Self-reference fails with [[BEVEL094]]. Store the slugs instead and look them up when rendering:

```csharp title="Data/Posts/BlogPost.cs"
[DataSource("Posts", "./*.md")]
public sealed record BlogPost(
    [Unique(IgnoreCase = true)] string Slug,
    string Title,
    string[]? RelatedSlugs = null);
```

```razor title="Pages/PostPage.razor"
@inject ISiteData Data
@inject ISiteLinks Links

@foreach (var related in Data.Posts.Where(p =>
    Post.RelatedSlugs?.Contains(p.Slug) == true))
{
    <a href="@Links.To(related)">@related.Title</a>
}

@code {
    [Parameter, EditorRequired]
    public BlogPost Post { get; set; } = default!;
}
```

## Validation rules

- An empty key, unknown id, or duplicate key in the target dataset fails the build.
- A reference to an item removed by a processor fails the build and names the processor. See <xref:content/drafts>.
- A member cannot combine `[Reference]` and `[Process]`.
- After processors run, a non-nullable `[Reference]` property that is still `null` fails with [[BEVEL092]].

## Related

- <xref:content/groups>
- <xref:content/required-and-unique>
