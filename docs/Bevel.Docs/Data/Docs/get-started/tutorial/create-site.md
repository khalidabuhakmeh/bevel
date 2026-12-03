---
title: 1. Create the site
description: Create an ASP.NET Core app, add Bevel, load a site settings file, and render a home page.
order: 1
since: "0.1"
---

```bash
mkdir Bevel.Conference && cd Bevel.Conference
dotnet new web -n Bevel.Conference -f net10.0 -o .
dotnet add package Bevel
```

By the end of this step you have a home page that shows your conference name, date, city and tagline. All of it comes from a settings file.

> [!NOTE]
> The tutorial names the project `Bevel.Conference`, so every namespace matches the code blocks. Use another name if you like, and change the namespaces to match.

::: steps
### Write the settings file
Bevel loads files under `Data/` at build time. Create `Data/Site/site.yaml`:

<<< @/samples/Bevel.Conference/Data/Site/site.yaml title="Data/Site/site.yaml"

### Describe it with a record
Create `Data/Site/SiteConfig.cs`. The attribute names the dataset (`Site`) and points at the file. The path is relative to this `.cs` file:

<<< @/samples/Bevel.Conference/Data/Site/SiteConfig.cs title="Data/Site/SiteConfig.cs"

When you build, Bevel generates `ISiteData` with a `Site` property of type `SiteConfig`. The compiler now knows every setting you have.

### Add a layout
Create `Components/MainLayout.razor`. It holds the `<html>` shell that every page shares:

```razor title="Components/MainLayout.razor"
@inherits LayoutComponentBase
@inject ISiteData Data
@inject ISiteLinks Links

<!DOCTYPE html>
<html lang="en">
<head>
  <meta charset="utf-8"/>
  <meta name="viewport"
        content="width=device-width, initial-scale=1.0"/>
  <meta name="description" content="@Data.Site.Description"/>
  <link rel="stylesheet" href="@Links.Asset("/css/site.css")"/>
  <SectionOutlet SectionName="head"/>
</head>
<body>
<header class="site-header">
  <a class="brand" href="@(Links.To<HomePage>())">
    Bevel Conf <span>2027</span>
  </a>
</header>
<main>
  @Body
</main>
<footer class="site-footer">
  <p>@Data.Site.Title · @Data.Site.City · Made with
    <a href="https://github.com/khalidabuhakmeh/bevel">Bevel</a></p>
</footer>
</body>
</html>
```

`Links` builds URLs. `Links.Asset` adds your path base to a file such as the stylesheet. `Links.To<HomePage>()` finds the URL of a page from its route.

> [!WARNING]
> Put parentheses around `Links.To<HomePage>()` inside an attribute: `href="@(Links.To<HomePage>())"`. Without them, Razor reads the `<HomePage>` as a tag and you get error CS8974.

### Add the imports
Create `_Imports.razor` in the project root so every component sees the same namespaces:

```razor title="_Imports.razor"
@using Microsoft.AspNetCore.Components
@using Microsoft.AspNetCore.Components.Web
@using Microsoft.AspNetCore.Components.Sections
@using Bevel
@using Bevel.Conference
@using Bevel.Conference.Data
@using Bevel.Conference.Components
@using Bevel.Conference.Pages
```

### Add the styles
Copy [`wwwroot/css/site.css`](https://github.com/khalidabuhakmeh/bevel/blob/main/samples/Bevel.Conference/wwwroot/css/site.css) from the sample into your `wwwroot/css/` folder. It is 51 lines of plain CSS. You do not need to read it.

### Write the home page
Create `Pages/HomePage.razor`:

```razor title="Pages/HomePage.razor"
@layout MainLayout
@inject ISiteData Data

<SectionContent SectionName="head">
  <title>@Data.Site.Title</title>
</SectionContent>

<section class="hero">
  <p class="eyebrow">May 12–13, 2027 · @Data.Site.City</p>
  <h1>@Data.Site.Title</h1>
  <p class="lead">@Data.Site.Tagline</p>
</section>
```

### Map it
Replace `Program.cs`. `AddBevel` turns Bevel on. `MapStatic` says "this page lives at this URL":

```csharp title="Program.cs"
using Bevel.Conference.Pages;

var builder = WebApplication.CreateBuilder(args);
builder.AddBevel();

var app = builder.Build();

app.UseStaticFiles();

app.MapStatic<HomePage>("/");

app.Run();
```

`UseStaticFiles` serves your stylesheet while you run the site live.

### Check your files
Every file sits where Bevel and Razor look for it. Yours should match this:

```text
Bevel.Conference/
├── Components/
│   └── MainLayout.razor
├── Data/
│   └── Site/
│       ├── SiteConfig.cs
│       └── site.yaml
├── Pages/
│   └── HomePage.razor
├── wwwroot/
│   └── css/
│       └── site.css
├── Bevel.Conference.csproj
├── Program.cs
└── _Imports.razor
```
:::

## Run it

```bash
dotnet watch
```

Open the URL it prints. You should see the page below: the conference name, a tagline, and nothing else yet.

<Screenshot Src="/img/tutorial/create-site.png" Alt="A cream-colored page with the Bevel Conf 2027 logo, a date and city line, a large title and the tagline Two days of static sites, written in C#." Caption="Step 1: a home page driven by site.yaml." />

Change `tagline` in `site.yaml` and save. The page updates. That is the whole loop: edit a file, see a page.

> [!NOTE]
> **Why it works this way.** Bevel turns `site.yaml` into C# during the build. If you misspell `Data.Site.Tagline`, the compiler tells you. If you delete `tagline` from the YAML, the build fails with a message that names the file.

Next: <xref:get-started/tutorial/speakers>.
