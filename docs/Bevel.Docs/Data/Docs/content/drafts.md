---
title: Drafts and removing items
description: Drop drafts or any other item from a dataset with a record processor that returns ProcessResult.Remove.
order: 10
since: "0.1"
---

Bevel has no built-in draft switch, so you add one with a record processor. Return `ProcessResult.Remove` to hide unfinished posts in production while keeping them visible while you write.

```markdown title="Data/Posts/upcoming.md"
---
title: Upcoming feature
draft: true
---
Work in progress.
```

```csharp title="Data/Posts/DropDrafts.cs"
using Microsoft.Extensions.Hosting;

[DataSource("Posts", "./*.md")]
[Process<DropDrafts>]
public sealed record BlogPost(
    string Slug,
    string Title,
    bool Draft = false);

public sealed class DropDrafts(IHostEnvironment env)
    : IProcessor<BlogPost>
{
    public ProcessResult<BlogPost> Process(BlogPost post)
        => post.Draft && !env.IsDevelopment()
            ? ProcessResult.Remove
            : post;
}
```

## Export without drafts

Debug builds run build-time code as `Development`, which keeps drafts visible in `dotnet watch`. Export with `-c Release` (or set `ASPNETCORE_ENVIRONMENT=Production`) so drafts are removed:

```bash title="Terminal"
dotnet run -c Release -- --bevel-build
```

Checking `!env.IsDevelopment()` instead of `env.IsProduction()` also keeps drafts out of Staging and preview builds. To remove drafts in every environment, drop the environment check and always return `ProcessResult.Remove`.

## What removal does

- A removed item is excluded from later record processors, `ISiteData`, groups, and `[Unique]` checks.
- A `[Reference]` pointing to a removed item fails the build and names the processor that removed it.
- Removal is not allowed in a single-object dataset ([[BEVEL093]]), and member processors cannot remove items.

## Related

- <xref:content/processors>
- <xref:content/build-environment>
