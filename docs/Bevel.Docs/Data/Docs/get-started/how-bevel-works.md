---
title: How Bevel works
seoTitle: "How Bevel works: from data files to static HTML in .NET"
description: How files under Data/ become typed C# data, how pages read it, and how an export writes static HTML.
order: 4
since: "0.1"
card:
  title: How Bevel works
  description: Files in, typed C# out, plain HTML on disk.
  template: hero
---

Files go in. Typed C# comes out. Your pages render it live, or Bevel writes it to disk as HTML.

![Diagram: files under Data/ go through the prebuild step into a typed ISiteData. Razor pages mapped with MapStatic read it and render live while developing or as static files on export.](/img/how-it-works.svg)

## The four ideas

Every Bevel site is built from four ideas. They run in order, and each hands its result to the next: from a file on disk to a page in a browser.

### Dataset
A **dataset** is one named collection of content, such as `Sessions` or `Speakers`. You declare it with a C# record and a [`[DataSource]`](xref:reference/attributes#datasource) attribute. The attribute names the dataset and points at the files.

<<< @/samples/Bevel.Conference/Data/Sessions/Session.cs#sessions-record title="Data/Sessions/Session.cs"

Each Markdown file under `Data/Sessions/` becomes one `Session`. The front matter fills the record's properties, and the body becomes `RawMarkdown`:

<<< @/samples/Bevel.Conference/Data/Sessions/keynote-static-first.md {1-8} title="Data/Sessions/keynote-static-first.md"

### Prebuild
The **prebuild** runs during `dotnet build`, before your project compiles. Its MSBuild target is `BevelPrebuild`. It reads every dataset, checks it, and generates [`ISiteData`](xref:content/datasets). That interface has one typed property per dataset. The checks include `[Reference]` links between datasets, `[Unique]` keys, `OrderBy`, and groups such as this one:

<<< @/samples/Bevel.Conference/Data/Sessions/Session.cs#schedule-group title="Data/Sessions/Session.cs"

The generated code looks like this. This is a simplified sketch, not the exact output:

```csharp title="Generated (simplified)"
public partial interface ISiteData
{
    SiteConfig Site { get; }
    IReadOnlyList<Speaker> Speakers { get; }
    // A list with a group on it gets its own collection
    // type, so the Days group from [GroupByDate] is
    // available as Sessions.Days.
    SessionsCollection Sessions { get; }
    // Venue, Sponsors and Announcements follow the same shape.
}
```

### Pages
Your **pages** are Razor components. They `@inject ISiteData Data` and read typed properties, such as `Data.Sessions`. You give them URLs with [`MapStatic`](xref:pages/map-static).

<<< @/samples/Bevel.Conference/Pages/SessionPage.razor#session-page title="Pages/SessionPage.razor"

<<< @/samples/Bevel.Conference/Program.cs#home-route title="Program.cs"

<<< @/samples/Bevel.Conference/Program.cs#session-route title="Program.cs"

### Export
An **export** renders every mapped page and writes the result to disk as static files.

```bash title="Terminal"
dotnet run -c Release -- --bevel-build
```

The app binds no port and exits when it is done. It writes the site to `wwwroot/`, plus `wwwroot/.bevel-output.json`, a manifest of the files it wrote.

## What happens inside the prebuild

The prebuild does more than read files. It follows this order:

![Diagram: the prebuild reads files, binds them to records, runs processors that can remove items, then applies OrderBy, [Unique], references and groups, and writes a snapshot.](/img/data-step.svg)

Processors come in two kinds:

- A member processor, `[Process<T>]` on a property, runs once per item while Bevel binds the file to your record.
- A dataset processor, `[PostProcess<T>]` on the item type, runs on the whole list. It can remove items, such as drafts.

Both kinds run before `OrderBy`, `[Unique]`, references and groups. A mistake fails the build with an error that names the file. Read the full list in <xref:content/processors>.

## The data graph

Bevel builds a graph of every dataset from `[DependsOn]` and `[Reference]`, then runs datasets in dependency order. It stores each one as an embedded JSON resource and reads it once, on first use. Layers, `LoadOrder` and resource names are in <xref:reference/internals>.

## Live, exported or served

While you develop, the app renders pages live. When you are ready, `dotnet run -c Release -- --bevel-build` writes plain HTML. If your ASP.NET Core app serves the site, Bevel can answer from the exported files in production.

![Diagram: when an ASP.NET Core app serves the site, Development renders pages live. In other environments Bevel serves the exported file when it matches its recorded hash, and renders live with a warning when the file is missing or changed. On a static host, the host serves the files and handles fallbacks.](/img/serving.svg)

> [!NOTE]
> **Why it works this way.** Bevel does the slow work at build time, so your pages read typed data from memory. The compiler checks every property you use, and a bad data file fails the build instead of a visitor's request.

## Related

- <xref:get-started/tutorial>
- <xref:content/datasets>
- <xref:pages/map-static>
- <xref:content/processors>
