---
title: Quickstart
seoTitle: "Quickstart: Build a .NET static site with Bevel"
description: Create a Bevel site from a template, run it live, and export static HTML in five minutes.
order: 3
since: "0.1"
---

Create a Bevel site from a template, run it live, and export it as static HTML. You need the .NET 10 SDK first (see <xref:get-started/install>).

## Create the site

Four steps take you from an empty folder to a running site and its exported HTML.

::: steps
### Install the templates :since[0.2]
Install the templates once per machine.

```bash title="Terminal"
dotnet new install Bevel.Templates
```

### Create a site
Pick from a minimal site or other Bevel templates. Use `bevel` for a minimal site, or `bevel-blog` for a blog with sample posts.

```bash title="Terminal"
dotnet new bevel -n MySite     # or: dotnet new bevel-blog -n MyBlog
cd MySite
```

### Run the site live
`dotnet watch --no-hot-reload` renders pages on demand and refreshes the browser on edits. Keep the flag: without it, watch skips `Data/` edits. See <xref:deploy/dev-vs-production#live-reload>.

```bash title="Terminal"
dotnet watch --no-hot-reload
```

Open the URL it prints to see your Bevel-powered site.

`dotnet watch` runs a Debug build, and a Debug build runs build-time code as `Development`. Drafts stay visible while you write. See <xref:content/drafts>.

### Export the site
Export with `-c Release`. A Release build runs build-time code as `Production`, so drafts are left out.

```bash title="Terminal"
dotnet run -c Release -- --bevel-build
```

The app binds no port, writes the site to `wwwroot/`, and exits. You find `index.html` there. Copy `wwwroot/` to any static host. See <xref:deploy/exporting> and <xref:get-started/tutorial/ship>.
:::

## Template options

| Option | Templates | Meaning |
| :--- | :--- | :--- |
| `--site-title "My Site"` | `bevel`, `bevel-blog` | Site title. Keep it JSON/YAML-safe: no double quotes or backslashes. |
| `--base-path /repo` | `bevel`, `bevel-blog` | Sets `BevelOptions.PathBase` for hosting under a sub-path such as GitHub project pages. |
| `--no-sample-content` | `bevel-blog` | Only one `welcome.md` starter post instead of the sample posts. |

```bash title="Terminal"
dotnet new bevel-blog -n MyBlog \
    --site-title "My Blog" \
    --base-path /my-blog \
    --no-sample-content
```

Each template references the `Bevel` package version it shipped with (`bevel-blog` also references `Bevel.Markdown` at the same version). A GitHub Pages workflow option is planned. Until then, copy the workflow from <xref:get-started/tutorial/ship>.

You can also pick options with the command builder:

<TemplatePicker />

## Markdown out of the box :since[0.4]

The `bevel-blog` template uses `Bevel.Markdown`, an optional package that gets you going quickly. It renders posts with `<MarkdownContent>`, builds a table of contents, and computes excerpts, word counts and reading time at build time. You set it up once in `Data/SiteMarkdown.cs`. This is the blog sample's:

<<< @/samples/Bevel.SampleBlog/Data/SiteMarkdown.cs#site-markdown title="Data/SiteMarkdown.cs"

You don't need it. Bevel itself doesn't render Markdown: it hands you the body as `RawMarkdown`, so you can use any renderer you like. To add the package to another site:

```bash title="Terminal"
dotnet add package Bevel.Markdown
```

See <xref:extensions/bevel-markdown>.

## Set up a site by hand

This walkthrough starts from nothing and ends with `wwwroot/index.html`. It is what the `bevel` template sets up for you. Replace `MySite` with your project name wherever it appears in a namespace.

::: steps
### Create an app
```bash title="Terminal"
mkdir MySite && cd MySite
dotnet new web -n MySite -f net10.0 -o .
dotnet add package Bevel
```

### Add data
Bevel loads data files under `Data/` at build time. You tell it which files with a C# record. Create `Data/Site/site.json`:

```json title="Data/Site/site.json"
{ "title": "My Site" }
```

Next to it, create `Data/Site/SiteInfo.cs`. The [`[DataSource]`](xref:reference/attributes#datasource) attribute names the dataset (`Site`) and points at the file, relative to this `.cs` file:

```csharp title="Data/Site/SiteInfo.cs"
namespace MySite.Data.Site;

[DataSource("Site", "./site.json")]
public sealed record SiteInfo(string Title);
```

When you build, Bevel generates an [`ISiteData`](xref:content/datasets) interface with a `Site` property of type `SiteInfo`.

### Add a page
Create `_Imports.razor` in the project root:

```razor title="_Imports.razor"
@using Microsoft.AspNetCore.Components.Web
@using Bevel
```

Then create `Pages/HomePage.razor`:

```razor title="Pages/HomePage.razor"
@inject ISiteData Data
<html>
<head><title>@Data.Site.Title</title></head>
<body><h1>@Data.Site.Title</h1></body>
</html>
```

### Map the page
Replace `Program.cs`. [`MapStatic`](xref:pages/map-static) gives the page a URL:

```csharp title="Program.cs"
using MySite.Pages;

var builder = WebApplication.CreateBuilder(args);
builder.AddBevel();

var app = builder.Build();
app.MapStatic<HomePage>("/");
app.Run();
```

### Check your files
Your project now looks like this:

```text
MySite/
├── Data/
│   └── Site/
│       ├── SiteInfo.cs
│       └── site.json
├── Pages/
│   └── HomePage.razor
├── MySite.csproj
├── Program.cs
└── _Imports.razor
```

### Run the site
```bash title="Terminal"
dotnet run
```

Open the URL it prints. In the Development environment the page renders live. Edit `HomePage.razor` or `site.json`, then refresh. For automatic rebuilds, use `dotnet watch --no-hot-reload` instead.

### Export the site
```bash title="Terminal"
dotnet run -c Release -- --bevel-build
```

Bevel renders every mapped page and writes `wwwroot/index.html`. The app binds no port and exits when it is done. Copy `wwwroot` to any static host. Bevel also writes `wwwroot/.bevel-output.json`, a manifest of the files it wrote. You can leave it out of your upload.
:::

## Host the site under a sub-path

GitHub project sites live at `https://you.github.io/repo/`. Set `PathBase` and every link and asset follows. This is a real snippet from the conference sample:

<<< @/samples/Bevel.Conference/Program.cs#pathbase {2-3} showLineNumbers title="Program.cs"

See <xref:BevelOptions.PathBase> for the rules.

> [!NOTE]
> **Why it works this way.** The template gives you a page, a dataset and a route. Those are the three things every Bevel site has. Everything else is more of the same.

## Related

- <xref:get-started/tutorial> — Build something bigger.
- <xref:get-started/how-bevel-works> — Learn how the pieces fit.
- <xref:get-started/tutorial/ship> — Publish your site.
