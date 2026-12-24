---
title: Templates
description: The bevel and bevel-blog dotnet new templates, their options and what each one creates.
order: 1
since: "0.2"
---

The templates give you a working Bevel site in one command. Pick one below, or add the social card item template to an
existing project.

```bash title="Terminal"
dotnet new install Bevel.Templates
dotnet new bevel-blog -n MyBlog --site-title "My Blog"
```

<TemplatePicker />

The `Bevel.Templates` package adds two project templates and one item template
(see [below](#the-bevel-socialcard-item-template)). Each pins its `Bevel` package reference to the version of the
template pack, set when the pack is built.

| Template          | Short name   | What you get                                             |
|-------------------|--------------|----------------------------------------------------------|
| Bevel static site | `bevel`      | A minimal site: one dataset, one Razor page.             |
| Bevel blog        | `bevel-blog` | A Markdown blog with authors, paging, RSS and a sitemap. |

## Options

| Option                | Templates    | Default                                                   | Meaning                                                                        |
|-----------------------|--------------|-----------------------------------------------------------|--------------------------------------------------------------------------------|
| `--site-title`        | both         | `My Bevel Site` (`bevel`), `My Bevel Blog` (`bevel-blog`) | The site title. Keep it JSON-safe: no double quotes or backslashes.            |
| `--base-path`         | both         | empty                                                     | Path base for hosting under a sub-path such as `/repo` (GitHub project pages). |
| `--no-sample-content` | `bevel-blog` | `false`                                                   | Include only `Data/Posts/welcome.md` instead of the sample posts.              |

The name you pass with `-n` becomes the project name and folder.

## The bevel template

```tree
MyBevelSite/
├── MyBevelSite.csproj
├── Program.cs
├── Components/
│   └── MainLayout.razor
├── Data/
│   └── Site/
│       ├── SiteInfo.cs
│       └── site.json
├── Pages/
│   └── HomePage.razor
└── wwwroot/
    └── css/site.css
```

You get one `Site` dataset loaded from `site.json`, a layout and a home page. Start here when you want to add your own
datasets.

## The bevel-blog template

```tree
MyBlog/
├── MyBlog.csproj
├── Program.cs
├── Components/
│   ├── MainLayout.razor
│   └── PostCard.razor
├── Data/
│   ├── DataStartup.cs
│   ├── SiteMarkdown.cs
│   ├── Authors/
│   │   ├── Author.cs
│   │   └── authors.json
│   ├── Posts/
│   │   ├── BlogPost.cs
│   │   ├── PostProcessors.cs
│   │   ├── hello-world.md
│   │   ├── draft-post.md
│   │   └── folder-post/
│   └── Site/
│       ├── SiteConfig.cs
│       └── site.yaml
└── Pages/
    ├── HomePage.razor
    ├── PostPage.razor
    ├── AboutPage.razor
    └── NotFoundPage.razor
```

- Posts live in `Data/Posts/*.md`, or `Data/Posts/<slug>/index.md` with images beside them.
- `draft: true` keeps a post out of Release exports. Drafts show in `dotnet watch` and Debug builds.
- Set `BevelOptions.SiteUrl` in `Program.cs` to your site's origin, with no path. The RSS feed
  (<xref:extensions/bevel-feeds>) and the sitemap use it.
- The template references `Bevel`, `Bevel.Markdown`, `Bevel.Feeds` and `Bevel.SocialCards`.
- With `--no-sample-content`, only `welcome.md` is included. Without it, you get `hello-world.md`, a folder post with an
  image and a draft, and no `welcome.md`.

> [!WARNING]
> Always export with `-c Release` (or `dotnet publish -p:BevelExportOnPublish=true`). A Debug build runs build-time code
> as `Development`, and the `DropDrafts` processor keeps drafts there. `dotnet run -- --bevel-build` in Debug would
> publish your drafts.

## The bevel-socialcard item template

<Since Version="0.6" />

```bash title="Terminal"
dotnet new bevel-socialcard -n SocialCard
dotnet new bevel-socialcard -n SocialCard --style blueprint
```

Use the `bevel-socialcard` item template inside a project that already uses `Bevel.SocialCards` to add an editable card to the project
you run it in.

| Option         | Default         | Meaning                                                                                             |
|----------------|-----------------|-----------------------------------------------------------------------------------------------------|
| `-n`, `--name` | `SocialCard`    | The component class name. It must not be `DefaultSocialCard`, which is the package's built-in card. |
| `--style`      | `minimal-light` | Copies that style's background and CSS into `wwwroot/cards/`. Choose `none` to skip the copy.       |

You get `Components/SocialCard.razor` (`@inherits SocialCardComponent`), `wwwroot/cards/social-card.css` and a short
README. The template prints the lines to register it:

```csharp title="Program.cs" nocompile
builder.Services.AddBevelSocialCards(o =>
{
    o.UseTemplate<SocialCard>();
    o.Stylesheets.Add("cards/social-card.css");
});
```

The stylesheet is plain CSS on purpose: scoped `.razor.css` does not apply to a card.
See <xref:extensions/bevel-socialcards> for the reason and for every field a social card template can read.

## Preview and export

```bash title="Terminal"
# live pages, reload on every edit
dotnet watch --no-hot-reload
# static HTML into wwwroot/
dotnet run -c Release -- --bevel-build
```

The export goes into `wwwroot/`, which is git-ignored. `wwwroot/css/` is kept. Deploy that folder to any static host.
See <xref:reference/cli-and-environment>.

## Related

- <xref:reference/options>
- <xref:reference/cli-and-environment>
