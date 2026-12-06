---
title: How Bevel works
description: How files under Data/ become typed C# data, how pages read it, and how an export writes static HTML.
order: 3
since: "0.1"
card:
  title: How Bevel works
  description: Files in, typed C# out, plain HTML on disk.
  template: hero
---

Files go in. Typed C# comes out. Your pages render it live, or Bevel writes it to disk as HTML.

![Diagram: files under Data/ go through the prebuild step into a typed ISiteData. Razor pages mapped with MapStatic read it and render live while developing or as static files on export.](/img/how-it-works.svg)

## The four ideas

- A **dataset** is one named collection of content, such as `Posts` or `Authors`. You declare it with a C# record and a [`[DataSource]`](xref:reference/attributes#datasource) attribute.
- The **prebuild** is the step that runs during `dotnet build`, before your project compiles. It reads every dataset, checks it, and generates [`ISiteData`](xref:content/datasets). That interface has one typed property per dataset. Its MSBuild target is `BevelPrebuild`.
- Your **pages** read `ISiteData`. You route them with [`MapStatic`](xref:pages/map-static).
- An **export** renders every mapped page and writes the result to disk as static files.

## What happens inside the prebuild

The prebuild does more than read files. It follows this order:

![Diagram: the prebuild reads files, binds them to records, runs processors that can remove items, then applies OrderBy, [Unique], references and groups, and writes a snapshot.](/img/data-step.svg)

Read the full list in <xref:content/processors>. The short version: Bevel binds each file to your record, runs your processors, then sorts, checks uniqueness, resolves references and builds groups. A mistake fails the build with an error that names the file.

## The data graph

Bevel builds a graph of every dataset from `[DependsOn]` and `[Reference]`, then runs datasets in dependency order. It stores each one as an embedded JSON resource and reads it once, on first use. Layers, `LoadOrder` and resource names are in <xref:reference/internals>.

## Live, exported or served

While you develop, the app renders pages live. When you are ready, `dotnet run -- --bevel-build` writes plain HTML. If your ASP.NET Core app serves the site, Bevel can answer from the exported files in production.

![Diagram: when an ASP.NET Core app serves the site, Development renders pages live. In other environments Bevel serves the exported file when it matches its recorded hash, and renders live with a warning when the file is missing or changed. On a static host, the host serves the files and handles fallbacks.](/img/serving.svg)

> [!NOTE]
> **Why it works this way.** Bevel does the slow work at build time, so your pages read typed data from memory. The compiler checks every property you use, and a bad data file fails the build instead of a visitor's request.

## Related

- <xref:get-started/tutorial>
- <xref:content/datasets>
- <xref:pages/map-static>
