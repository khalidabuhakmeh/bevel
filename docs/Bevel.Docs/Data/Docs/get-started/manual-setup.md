---
title: Set up a site by hand
seoTitle: "Add Bevel to an ASP.NET Core app manually"
description: Add the Bevel package to a new or existing ASP.NET Core Web SDK project, load a dataset, map a Razor page, and export HTML.
order: 2
since: "0.1"
---

Start from an empty folder or an existing ASP.NET Core app. You need the .NET 10 SDK or later and a project that uses the Web SDK (`Microsoft.NET.Sdk.Web`).

```bash title="Terminal"
dotnet add package Bevel
```

> [!TIP]
> Prefer a ready-made starter? Use the [quickstart](xref:get-started/quickstart) to scaffold a site from a template in five minutes.

## Add Bevel and your first page

Replace `MySite` with your project name wherever it appears in a namespace.

::: steps
### Create the project and add Bevel
If you already have an ASP.NET Core Web SDK project, skip to `dotnet add package Bevel`.

```bash title="Terminal"
mkdir MySite && cd MySite
dotnet new web -n MySite -f net10.0 -o .
dotnet add package Bevel
```

### Add data
Bevel loads files under `Data/` at build time. Create `Data/Site/site.json`:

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

```tree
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

### Run it live
Start the site with `dotnet watch`. In Development, Bevel reloads edits to `Data/`, CSS, images, and Razor automatically without restarting the server for content or CSS changes:

```bash title="Terminal"
dotnet watch
```

Open the URL `dotnet watch` prints. Edit `HomePage.razor` or `site.json` and save to see the page update.

### Export static HTML
Run the app with `--bevel-build` to write plain HTML into `wwwroot/`:

```bash title="Terminal"
dotnet run -c Release -- --bevel-build
```

The app binds no port, writes `wwwroot/index.html`, and exits:

```text
Bevel exported 1 static files and 0 assets to '<project>/wwwroot' in 12ms.
```

Upload `wwwroot/` to any static host.
:::

## Related

- <xref:get-started/local-development>
- <xref:get-started/how-bevel-works>
- <xref:get-started/tutorial>
- <xref:deploy/exporting>
