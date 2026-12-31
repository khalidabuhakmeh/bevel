---
title: Starter kits
description: Fork a ready-to-deploy Bevel repository and publish your site to GitHub Pages, GitLab Pages, Netlify, or Cloudflare.
order: 3
since: "0.17"
---

Starter kits are complete, forkable Bevel repositories already wired up for static hosting. Pick a kit below to launch a site in minutes without running `dotnet new` first. Looking for in-repo reference projects instead? Browse <xref:community/samples>.

## Bevel Blog Starter

The blog starter runs on .NET 11 with all nine blog-ready Bevel packages preconfigured and a single YAML file for branding, themes, colors, and feature toggles.

<Screenshot Src="/img/community/blog-starter-light.png" Dark="/img/community/blog-starter-dark.png" Alt="Bevel Blog Starter home page showing a header with search and theme toggle, editorial serif title, three blog posts with tags, and a Built with Bevel footer link." Caption="Bevel Blog Starter in its default editorial theme (light and dark modes)." Priority="true" />

> [!TRY]
> [Use this template on GitHub](https://github.com/khalidabuhakmeh/bevel-blog-starter/generate) · [Deploy to Netlify](https://app.netlify.com/start/deploy?repository=https://github.com/khalidabuhakmeh/bevel-blog-starter) · [Deploy to Cloudflare](https://deploy.workers.cloudflare.com/?url=https://github.com/khalidabuhakmeh/bevel-blog-starter) · [Browse the repository](https://github.com/khalidabuhakmeh/bevel-blog-starter)

Every host runs the same `./scripts/export.sh` script and infers your site URL and sub-path automatically. You can also fork or import the repository into GitLab and run the included `.gitlab-ci.yml` pipeline for GitLab Pages.

What comes in the box:

- Four light and dark theme presets (`editorial`, `minimal`, `classic`, and `bevel`) plus hex accent color overrides and logo replacement in `Data/Site/site.yaml`.
- All nine packages wired up and toggleable: `Bevel`, `Bevel.Markdown`, `Bevel.Feeds` (RSS, Atom, and JSON Feed), `Bevel.SocialCards`, `Bevel.StructuredData`, `Bevel.Images`, `Bevel.Pagefind`, `Bevel.Minify`, and `Bevel.Editor`.
- Technical writing extras: vendored MicroLighter syntax highlighting (40+ grammars including C# and Razor) with Copy buttons, plus lazy-loaded Mermaid diagrams that re-theme for light and dark mode.
- Configurable footer attribution (`text`, `badge`, `footer-badge`, or off).

### Customize in minutes

Most changes happen in data files without editing C#:

| What you want to change | Location |
| --- | --- |
| Title, tagline, logo, theme, colors, nav, feature flags, footer | `Data/Site/site.yaml` |
| Author name, role, bio, profile link, and avatar | `Data/Authors/authors.yaml`, `wwwroot/img/author-avatar.png` |
| About page | `Data/Pages/about.md` |
| Blog posts and co-located images | `Data/Posts/` |
| Theme tokens, fonts, layout, and spacing | `Styles/site.css` |
| Custom domain (GitHub Pages) | `wwwroot/CNAME` |

### Run locally

Clone your copy and start the dev server in `Development` so live reload, draft previews, on-the-fly WebP images, and `Alt+Shift+E` browser editing work on the first run:

```bash title="Terminal"
ASPNETCORE_ENVIRONMENT=Development dotnet watch
```

Open `http://localhost:5080`. Draft posts (`draft: true`) appear locally and drop automatically on Release exports.

## Share your starter kit

Built a reusable Bevel starter for docs, a portfolio, a podcast, a conference, or a shop? Open a thread in [GitHub Discussions](https://github.com/khalidabuhakmeh/bevel/discussions) or submit a pull request to add your repository to this page.

## Related

- <xref:get-started/quickstart>
- <xref:recipes/blog>
- <xref:deploy/github-pages>
- <xref:community/samples>
- <xref:community/badges>
