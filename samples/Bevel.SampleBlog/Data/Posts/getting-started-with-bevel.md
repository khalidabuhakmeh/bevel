---
title: Getting Started with Bevel and ASP.NET Core
date: 2026-11-25
authorId: khalid
summary: How Bevel turns build-time data and Razor components into static HTML pages inside an ASP.NET Core app.
tags:
  - aspnetcore
  - bevel
  - razor
category: Guides
featured: true
contributors: [ada]
---
You shouldn't have to leave ASP.NET Core to build a static site. **Bevel** adds static pages to the Minimal API and Razor component model you already use.

## Loading data before compilation

Most static generators parse files while rendering templates. Bevel splits gathering data from rendering pages:

1. Before your project compiles, Bevel reads the files in `Data/` and runs any `IBevelDataLoader<T>` classes you wrote.
2. Built-in loaders handle JSON, YAML, Markdown, and XML. Custom C# loaders can query a database or an API, or combine collections.
3. Bevel stores the results in a generated `ISiteData` interface with one typed property per dataset. Data carries no routes. You declare each URL once, where you map the page.

```csharp
app.MapStatic<HomePage>("/");
app.MapStatic<PostPage>("/posts/{Slug}",
    (ISiteData data) => data.Posts);
```

## Live in development, files in production

Every static endpoint is a normal ASP.NET Core endpoint. The same code serves live requests under `dotnet watch` and writes static HTML when you run `dotnet run -- --bevel-build`.

> The C# compiler checks your content and your templates. Broken links and missing fields fail the build, not production.
