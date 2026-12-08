---
title: 1. Create the site
seoTitle: "Create a Bevel site: a .NET static site tutorial, step 1"
description: Create an ASP.NET Core app, add Bevel, load a site settings file, and render a home page.
order: 1
since: "0.1"
---

By the end of this step you have a home page that shows your conference name, date, city and tagline. All of it comes from a settings file.

```bash title="Terminal"
mkdir Bevel.Conference && cd Bevel.Conference
dotnet new web -n Bevel.Conference -f net10.0 -o .
dotnet add package Bevel
```

> [!NOTE]
> The tutorial names the project `Bevel.Conference`, so every namespace matches the code blocks. Use another name if you like, and change the namespaces to match.

::: steps
### Write the settings file
Bevel loads files under `Data/` at build time. Create `Data/Site/site.yaml`:

<<< @/samples/Bevel.Conference/Data/Site/site.yaml title="Data/Site/site.yaml"

### Describe the settings with a record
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
  <p class="fine">
    A fictional conference. Nothing here is for sale.
  </p>
  <p class="fine">Photos by
    <a href="https://unsplash.com/@@typegon">Kevin Gonzalez</a>
    and <a href="https://unsplash.com/@@novaspark">yanzheng xia</a>
    on <a href="https://unsplash.com">Unsplash</a>, used under the
    <a href="https://unsplash.com/license">Unsplash License</a>.
    They are illustrative, not of the fictional venue.</p>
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
Copy [`wwwroot/css/site.css`](https://github.com/khalidabuhakmeh/bevel/blob/main/samples/Bevel.Conference/wwwroot/css/site.css) from the sample into your `wwwroot/css/` folder. It is about 600 lines of plain CSS: design tokens, a type scale and a light and dark theme. You do not need to read it. The tutorial uses only its class names, such as `hero`, `speakers` and `session`.

Also copy the [`wwwroot/img`](https://github.com/khalidabuhakmeh/bevel/tree/main/samples/Bevel.Conference/wwwroot/img) folder. It holds two stock photos from Unsplash. The home page uses `atmosphere.jpg` as a banner under the hero. Use your own photos if you like, and keep the credit line in the footer for any photo that needs one.

### Write the home page
Create `Pages/HomePage.razor`. It injects `ISiteLinks` because `Links.Asset` adds your path base to the photo, the same way it does for the stylesheet:

```razor title="Pages/HomePage.razor"
@layout MainLayout
@inject ISiteData Data
@inject ISiteLinks Links

<SectionContent SectionName="head">
  <title>@Data.Site.Title</title>
</SectionContent>

<section class="hero">
  <p class="eyebrow">May 12–13, 2027 · @Data.Site.City</p>
  <h1>@Data.Site.Title</h1>
  <p class="lead">@Data.Site.Tagline</p>
</section>

<figure class="photo banner">
  <img src="@Links.Asset("/img/atmosphere.jpg")"
       width="2000" height="900" fetchpriority="high"
       decoding="async"
       alt="Silhouetted heads of an audience in a darkened hall,
            facing a large lit screen with a speaker on it."/>
</figure>
```

### Map the home page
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

## Run the site

```bash title="Terminal"
dotnet watch --no-hot-reload
```

Without the flag, `dotnet watch` hot-reloads code but skips the rebuild when you edit files under `Data/`. See <xref:deploy/dev-vs-production#live-reload>.

The output ends with the address to open:

```text title="Terminal"
info: Microsoft.Hosting.Lifetime[14]
      Now listening on: http://localhost:5123
```

Open that URL. You should see the page below: the conference name, a tagline and the banner photo, and nothing else yet.

<Screenshot Src="/img/tutorial/create-site-light.png" Dark="/img/tutorial/create-site-dark.png" Alt="The home page in the Bevel Conf 2027 design: the logo in the header, a date and city line, the title Bevel Conf 2027, the tagline Two days of static sites, written in C#, and a wide photo of a darkened audience facing a lit screen. The footer carries the photo credit." Caption="Step 1: a home page driven by site.yaml." />

Change `tagline` in `site.yaml` and save. The page updates. That is the whole loop: edit a file, see a page.

> [!NOTE]
> **Why it works this way.** Bevel turns `site.yaml` into C# during the build. If you misspell `Data.Site.Tagline`, the compiler tells you. If you delete `tagline` from the YAML, the build fails with a message that names the file.

Next: <xref:get-started/tutorial/speakers>.
