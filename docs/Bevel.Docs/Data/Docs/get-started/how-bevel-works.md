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

Files go in. Typed C# comes out. Your Razor pages render that data live while you work, and one command writes the finished site to disk as plain HTML.

<Screenshot Src="/img/get-started/how-bevel-works-light.png" Dark="/img/get-started/how-bevel-works-dark.png" Alt="Three-step diagram showing files under Data/ and Pages/ compiled at build time into typed ISiteData with non-null, [Unique], and [Reference] checks, then exported to static HTML, CSS, and feed files inside wwwroot/." Caption="Source files in Data/ and Pages/ compile into ISiteData and export to wwwroot/ by default." />

## The four ideas

Every Bevel site follows the same four steps in order, from a content file on disk to a finished HTML page.

### Dataset
A **dataset** is one named collection of content, such as `Sessions` or `Speakers`. You declare it with a C# record and a [`[DataSource]`](xref:reference/attributes#datasource) attribute that names the dataset and points at the files.

<<< @/samples/Bevel.Conference/Data/Sessions/Session.cs#sessions-record title="Data/Sessions/Session.cs"

Each Markdown file under `Data/Sessions/` becomes one `Session`. The front matter fills the record's properties, and the body becomes `RawMarkdown`:

<<< @/samples/Bevel.Conference/Data/Sessions/keynote-static-first.md {1-8} title="Data/Sessions/keynote-static-first.md"

### Prebuild
The **prebuild** runs automatically during `dotnet build`, before your project compiles. The prebuild reads every dataset, checks `[Unique]` keys and `[Reference]` links, computes groups such as `[GroupByDate]`, and generates [`ISiteData`](xref:content/datasets):

<<< @/samples/Bevel.Conference/Data/Sessions/Session.cs#schedule-group title="Data/Sessions/Session.cs"

```csharp title="Generated (simplified)" nocompile
public partial interface ISiteData
{
    // One property per [DataSource] dataset:
    SiteConfig Site { get; }
    IReadOnlyList<Speaker> Speakers { get; }
    // A dataset with a group gets its own collection type,
    // so [GroupByDate] exposes Sessions.Days.
    SessionsCollection Sessions { get; }
}
```

If a file has missing fields or a broken reference, `dotnet build` fails and points straight to the file.

### Pages
Your **pages** are Razor components. Collection pages `@inject ISiteData Data` to read typed lists such as `Data.Sessions`, while detail pages receive one item through `[Parameter]` and use `Links.To(...)` to link to related pages. You map both to URLs in `Program.cs` with [`MapStatic`](xref:pages/map-static):

<<< @/samples/Bevel.Conference/Pages/SessionPage.razor#session-page title="Pages/SessionPage.razor"

<<< @/samples/Bevel.Conference/Program.cs#home-route title="Program.cs"

<<< @/samples/Bevel.Conference/Program.cs#session-route title="Program.cs"

### Export
An **export** renders every mapped page and writes plain static files to disk:

```bash title="Terminal"
dotnet run -c Release -- --bevel-build
```

The app binds no port, writes the files into `wwwroot/` (or a folder you pass), and exits:

```tree
wwwroot/
├── index.html
├── sessions/
│   ├── keynote-static-first/
│   │   └── index.html
│   └── .../
└── speakers/
    └── .../
```

## Going deeper

Once you are comfortable with those four pieces, these guides cover the next layer:

- **Transform content at build time:** add member, record or dataset processors in <xref:content/processors>.
- **Serve from ASP.NET Core instead of a static host:** see <xref:deploy/dev-vs-production>.
- **Inspect generated resources and dataset dependency layers:** see <xref:reference/internals>.

## Related

- <xref:get-started/tutorial>
- <xref:content/datasets>
- <xref:pages/map-static>
- <xref:reference/internals>
