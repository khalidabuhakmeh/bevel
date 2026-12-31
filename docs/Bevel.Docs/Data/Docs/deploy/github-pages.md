---
title: Publish to GitHub Pages
description: Deploy your Bevel site to GitHub Pages with a complete GitHub Actions workflow, for project pages and user pages.
order: 2
since: "0.1"
---

Copy the GitHub Actions workflow below into your repository, then enable GitHub Pages.


```yaml title=".github/workflows/pages.yml" nocompile
name: Pages
on:
  push:
    branches: [main]
permissions:
  contents: read
  pages: write
  id-token: write
concurrency:
  group: pages
  cancel-in-progress: false
jobs:
  deploy:
    runs-on: ubuntu-latest
    environment:
      name: github-pages
      url: ${{ steps.deployment.outputs.page_url }}
    steps:
      - uses: actions/checkout@3d3c42e5aac5ba805825da76410c181273ba90b1 # v7.0.1
      - uses: actions/setup-dotnet@0f4a354dd5547a28c70b7853dbd95d5b67886e73 # v6.1.0
        with:
          dotnet-version: 10.0.x
      - name: Export the site
        run: dotnet run -c Release -- --bevel-build dist
        env:
          BEVEL_PATH_BASE: /${{ github.event.repository.name }}
          DOTNET_gcServer: 0
      - uses: actions/configure-pages@45bfe0192ca1faeb007ade9deae92b16b8254a0d # v6.0.0
      - uses: actions/upload-pages-artifact@fc324d3547104276b827a68afc52ff2a11cc49c9 # v5.0.0
        with:
          path: dist
      - id: deployment
        uses: actions/deploy-pages@368f82528645a54fb793d4d04e342629a3f51346 # v5.0.1
```

Commit this file, then turn on Pages (next step). Third-party actions are pinned to commit SHAs for reproducible builds; you can update them with Dependabot. The workflow passes the repository name as `BEVEL_PATH_BASE`, and `Program.cs` reads it.

::: steps
### Choose "GitHub Actions" as the Pages source
In your repository, open **Settings → Pages**. Under **Build and deployment**, set **Source** to **GitHub Actions**. Without this, the deploy job fails.

### Read the path base from the environment
Your site lives at `https://you.github.io/repo/`, so every link needs the `/repo` prefix. Read it from the environment, so the same code works locally and in CI:

<<< @/samples/Bevel.Conference/Program.cs#pathbase title="Program.cs"

When the variable is not set, the path base stays empty and `dotnet watch` serves at `/`.

### Push to main
The workflow exports into `dist` and uploads it. The deploy job publishes the artifact.
:::

## Project pages and user pages

| Site type | URL | Path base |
| --- | --- | --- |
| Project pages | `https://you.github.io/repo/` | `/repo` |
| User or organization pages (repository named `you.github.io`) | `https://you.github.io/` | none |
| Project with a custom domain | `https://docs.example.com/` | none |

The workflow above uses the repository name, which is right for project pages. For a user page or a custom domain, leave the variable empty:

```yaml title=".github/workflows/pages.yml (export step)" nocompile
      - name: Export the site
        run: dotnet run -c Release -- --bevel-build dist
        env:
          BEVEL_PATH_BASE: ""
```

> [!TIP]
> Add a `CNAME` file to `wwwroot` when you use a custom domain. Bevel copies `wwwroot` into the export.

## Use trailing slashes

:since[0.11] GitHub Pages answers `/about` with a 301 to `/about/` for the default `DirectoryIndex` style. GitHub does not document this, and it is not configurable. Set `TrailingSlash = Always` so your links, canonical URLs, and sitemap already use the slash:

```csharp title="Program.cs" nocompile
builder.AddBevel(options =>
{
    options.TrailingSlash = BevelTrailingSlash.Always;
});
```

Bevel's own server then redirects `/about` to `/about/` too, so what you see locally matches what you publish. See <xref:deploy/other-hosts#trailing-slashes>.

## Add SiteUrl for sitemaps

:since[0.3] If you use `MapSitemap`, set `SiteUrl` to the origin. A path is ignored, so keep the sub-path in `PathBase`:

```csharp title="Program.cs" nocompile
builder.AddBevel(options =>
{
    options.SiteUrl = "https://you.github.io";
    options.PathBase = "/repo";
});

var app = builder.Build();
app.UseStaticFiles();
app.MapStatic<HomePage>("/");
app.MapSitemap();
```

## Handle 404s

GitHub Pages serves a root `404.html` for unknown URLs. Map one:

<<< @/docs/Bevel.Docs/DocsRoutes.cs#pages-not-found title="DocsRoutes.cs"

> [!WARNING]
> GitHub Pages serves `404.html` from the site root. Links on that page need the path base. Use `Links.To` and `Links.Asset`, not hand-written `/` links, or turn on `RewriteHtmlLinks`.

## See a real workflow

This documentation site deploys with GitHub Pages to a custom domain (`https://getbevel.dev/`). Its workflow is [`.github/workflows/docs.yml`](https://github.com/khalidabuhakmeh/bevel/blob/main/.github/workflows/docs.yml). The deploy job is the part that matches yours:

<<< @/.github/workflows/docs.yml#deploy-job title=".github/workflows/docs.yml"

Its options set the site origin and trailing-slash style:

<<< @/docs/Bevel.Docs/DocsSiteOptions.cs#deploy-site title="DocsSiteOptions.cs"

If you host on a default project URL (`https://<user>.github.io/<repo>/`) instead of a custom domain, also set `options.PathBase = "/<repo>"` and `options.RewriteHtmlLinks = true`. See <xref:deploy/sub-paths> for the details.

## Related

- <xref:deploy/sub-paths>
- <xref:deploy/exporting>
- <xref:deploy/other-hosts>
- [How to host a static website for free](/blog/how-to-host-a-static-website-for-free/)
- [Azure Static Web Apps pricing for .NET teams](/blog/azure-static-web-apps-pricing-dotnet/)
