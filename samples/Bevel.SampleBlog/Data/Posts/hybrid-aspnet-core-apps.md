---
title: "Hybrid ASP.NET Core Apps: Mixing Static Pages and Live APIs"
date: 2026-11-18
authorId: khalid
summary: Pre-render your marketing, docs, and blog pages while Minimal APIs keep running in the same host.
tags:
  - aspnetcore
  - architecture
  - minimal-apis
category: Architecture
featured: false
contributors: [ada]
---
Most sites need both static HTML and dynamic endpoints. Docs, changelogs, and blogs work well as precomputed pages. Search, comments, and webhooks need live server code.

## Add it to the app you have

You don't rewrite `Program.cs` around a new framework. You add a few lines:

```csharp
var builder = WebApplication.CreateBuilder(args);
builder.AddBevel();

var app = builder.Build();
app.UseStaticFiles();

app.MapStatic<AboutPage>("/about");
app.MapGet("/api/search", (string? q, ISiteData data) =>
    Results.Ok(data.Posts.Where(p => p.Title.Contains(q ?? "", StringComparison.OrdinalIgnoreCase))));

app.Run();
```

Run `dotnet run` and ASP.NET Core serves everything. Run `dotnet run -- --bevel-build` and `AddBevel` switches to export mode: `app.Run()` writes the pages into `wwwroot` and exits without binding a port. Copy the files to GitHub Pages, Cloudflare Pages, or an S3 bucket. While the app runs, Bevel's endpoints take precedence over the exported files.
