---
title: Quickstart
seoTitle: "Quickstart: Build a .NET static site with Bevel"
description: Create a Bevel site from a template, run it live, and export static HTML in five minutes.
order: 1
since: "0.1"
---

Go from an empty folder to a running site and exported static HTML in five minutes. You need
the [.NET 10 SDK](https://dotnet.microsoft.com/download) or later.

```bash title="Terminal"
dotnet new install Bevel.Templates
dotnet new bevel -n MySite
cd MySite
dotnet watch
```

> [!NOTE]
> **Pre-1.0.** APIs may still change between minor versions. Check the <xref:help/changelog> when you upgrade.

## Create and export a site

Four steps install the templates, scaffold a site, run it live and export plain HTML.

::: steps

### Install the templates :since[0.2]

Install the project templates once per machine:

```bash title="Terminal"
dotnet new install Bevel.Templates
```

### Create a site

Pick `bevel` for a minimal starter:

```bash title="Terminal"
dotnet new bevel -n MySite
cd MySite
```

Or pick `bevel-blog` for a blog with Markdown posts, tags, and an RSS feed:

```bash title="Terminal"
dotnet new bevel-blog -n MyBlog
cd MyBlog
```

A minimal `bevel` project creates this layout:

```tree
MySite/
├── Data/
│   └── Site/
│       ├── SiteInfo.cs
│       └── site.json
├── Pages/
│   └── HomePage.razor
├── Properties/
│   └── launchSettings.json
├── MySite.csproj
├── Program.cs
└── _Imports.razor
```

### Run the site live

Start the dev server. In Development, Bevel reloads edits to `Data/`, CSS, images, and Razor automatically:

```bash title="Terminal"
dotnet watch
```

Open the URL printed in the terminal to view your site. See <xref:get-started/local-development> for IDE launch
profiles.

### Export static HTML

Run the export in Release mode:

```bash title="Terminal"
dotnet run -c Release -- --bevel-build
```

The app binds no port, writes your finished HTML to `wwwroot/`, and exits. Upload `wwwroot/` to any static host.
See <xref:deploy/exporting> and <xref:deploy/github-pages>.
:::

## Template options

Customize the scaffolded site with the flags below, or build the command interactively:

| Option                   | Templates             | Meaning                                                                 |
|:-------------------------|:----------------------|:------------------------------------------------------------------------|
| `--site-title "My Site"` | `bevel`, `bevel-blog` | Site title. Avoid double quotes and backslashes.                        |
| `--base-path /repo`      | `bevel`, `bevel-blog` | Sets `BevelOptions.PathBase` for sub-path hosting such as GitHub Pages. |
| `--no-sample-content`    | `bevel-blog`          | Creates only one `welcome.md` post instead of sample posts.             |

<TemplatePicker />

## Start from GitHub or GitLab

Want a live blog without running `dotnet new` first? Use the [`bevel-blog-starter`](https://github.com/khalidabuhakmeh/bevel-blog-starter) template repository. It includes GitHub Pages, GitLab Pages, Netlify, and Cloudflare configs, four light and dark themes configured in `Data/Site/site.yaml`, search, social cards, structured data, and local browser editing. See <xref:community/starters> for starter kits you can fork and deploy.

## Add Markdown rendering

The `bevel-blog` template comes preconfigured with <xref:extensions/bevel-markdown> to render Markdown, generate tables
of contents, and compute excerpts and reading time. To add it to a minimal `bevel` site, install the package:

```bash title="Terminal"
dotnet add package Bevel.Markdown
```

Then register it in both `Data/DataStartup.cs` and `Program.cs`. See <xref:extensions/bevel-markdown/setup> for the complete setup.

## Prefer to add Bevel by hand?

You do not need a template. See <xref:get-started/manual-setup> to add `Bevel` to an existing ASP.NET Core project or
wire up every file yourself.

## Related

- <xref:get-started/tutorial> — Build a complete conference site step by step.
- <xref:community/samples> — Browse 14 complete Bevel sample sites with screenshots.
- <xref:get-started/local-development> — Live reload, IDE profiles and dev tools.
- <xref:get-started/how-bevel-works> — See how datasets, pages and export connect.
- <xref:deploy/sub-paths> — Host under a sub-path such as GitHub Pages.
