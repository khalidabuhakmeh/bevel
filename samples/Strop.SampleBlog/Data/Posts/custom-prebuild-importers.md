---
title: Custom Prebuild Importers and Dependency Graphs
date: 2026-11-12
authorId: ada
summary: Chain data loaders with StropDependsOn and compute derived values at build time.
tags:
  - strop
  - compilers
category: Internals
featured: false
---
Not all site data lives in Markdown. You might read authors from JSON, navigation from XML, and settings from YAML, then compute reading statistics in C#.

## Chain loaders with `[StropDependsOn]`

Strop sorts your `IStropDataLoader<T>` implementations by their dependencies before it runs them:

```csharp
[StropDependsOn("Posts", "Tags")]
public sealed class BlogMetricsLoader : IStropDataLoader<BlogMetrics>
{
    public string Name => "Metrics";

    public Task<BlogMetrics> LoadAsync(StropLoadContext context, CancellationToken ct)
    {
        var posts = context.Get<IReadOnlyList<BlogPost>>("Posts");
        var tags = context.Get<IReadOnlyList<TagInfo>>("Tags");
        return Task.FromResult(new BlogMetrics(posts.Count, tags.Count, posts.Sum(p => p.WordCount)));
    }
}
```

When the build finishes, `Metrics` is stored in the compiled assembly as a UTF-8 JSON literal and read on first use. Serving traffic needs no database connection and no file parsing.
