---
title: Build and deploy
description: Export your Bevel site to plain files, then host it on GitHub Pages, any static host, or your own ASP.NET Core app.
order: 4
since: "0.1"
---

Deploying a Bevel site is one command and an upload. The pages below cover the command, then the host.

```bash title="Terminal"
dotnet run -c Release -- --bevel-build dist
```

That renders every page into `dist`. Upload the folder to any web host.

You can publish a Bevel site two ways:

- **Static hosting.** Upload the exported files to GitHub Pages, Netlify, S3, Azure Static Web Apps, or any web server.
  Bevel does not run there; the host serves the files and handles 404 pages, fallbacks, and redirects.
- **Your ASP.NET Core app.** Deploy the app with its exported `wwwroot`. Bevel answers its own routes alongside live
  endpoints such as APIs or sign-in pages.

Comparing hosting options? Read [how to host a static website for free](/blog/how-to-host-a-static-website-for-free/) or [Azure Static Web Apps pricing for .NET teams](/blog/azure-static-web-apps-pricing-dotnet/). For a pre-wired example with GitHub Pages, GitLab Pages, Netlify, and Cloudflare configs, see [`bevel-blog-starter`](https://github.com/khalidabuhakmeh/bevel-blog-starter).

::: cards
- [Export your site](xref:deploy/exporting){icon=output} — Write static files, and run steps after the export.
- [Publish to GitHub Pages](xref:deploy/github-pages){icon=publish} — A complete workflow for project and user pages.
- [Host under a sub-path](xref:deploy/sub-paths){icon=subdirectory_arrow_right} — Use `PathBase` when the site is not at the domain root.
- [Other hosts](xref:deploy/other-hosts){icon=cloud_upload} — Netlify, Cloudflare Pages, Azure Static Web Apps, S3, nginx, or your own app.
- [Development and production](xref:deploy/dev-vs-production){icon=toggle_on} — How your app serves the site live.
- [Authorization and exports](xref:deploy/authorization){icon=lock} — Why protected routes stop an export, and how to opt in.
:::
