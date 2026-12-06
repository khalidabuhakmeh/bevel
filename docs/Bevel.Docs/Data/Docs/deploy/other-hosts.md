---
title: Host on other platforms
description: Upload your exported Bevel site to Netlify, Cloudflare Pages, Azure Static Web Apps, S3, nginx, or run the ASP.NET Core app itself.
order: 4
since: "0.1"
---

Every static host needs the same three facts from you:

1. **The output folder.** Upload what `--bevel-build` wrote (for example `dist`).
2. **The base path.** Set <xref:BevelOptions.PathBase> only if the site is not at the domain root.
3. **A 404 page.** Map `/404.html` and tell the host to serve it for unknown URLs.

```bash title="Terminal"
dotnet run -c Release -- --bevel-build dist
```

On a static host, Bevel does not run. The host serves the files as they are, so set up 404 pages, fallbacks and redirects in the host's settings.

## Pick your host

::: tabs
### Netlify
- Build command: `dotnet run -c Release -- --bevel-build dist`
- Publish directory: `dist`
- Netlify serves a root `404.html` for unknown URLs by default.
- Keep the path base empty unless you serve from a sub-path.

== Cloudflare Pages
- Build command: `dotnet run -c Release -- --bevel-build dist`
- Build output directory: `dist`
- Cloudflare Pages serves a root `404.html` when it exists.
- Keep the path base empty on a project domain such as `your-project.pages.dev`.

== Azure Static Web Apps
- App location: your project folder. Output location: `dist`. Skip the host's own build, or give it a build step that runs the export.
- Add a `staticwebapp.config.json` file for the 404 page:

```json title="wwwroot/staticwebapp.config.json"
{ "responseOverrides": { "404": { "rewrite": "/404.html" } } }
```

== Amazon S3
- Upload the folder: `aws s3 sync dist s3://your-bucket --delete`
- Turn on static website hosting. Set the index document to `index.html` and the error document to `404.html`.
- Put a CDN in front to serve HTTPS. Redirect rules for directories belong to the CDN or bucket settings.

== nginx
```nginx
server {
    listen 80;
    root /var/www/mysite;
    index index.html;
    error_page 404 /404.html;
    location / {
        try_files $uri $uri/index.html $uri.html =404;
    }
}
```
:::

> [!NOTE]
> Settings and file names on hosts change. Check the host's documentation for the current option names. The three facts above stay the same.

## Choose an output style that matches the host

`DirectoryIndex` (default) writes `about/index.html`, and links look like `/about`. Most hosts serve that. If a host expects `.html` files, use `FlatHtml` (`about.html`, links like `/about.html`). See <xref:pages/links#choose-an-output-style>.

## Host the ASP.NET Core app itself

Run the app instead of uploading files when the site lives next to live endpoints such as APIs or sign-in pages. Export first, then publish with the exported `wwwroot`:

```bash title="Terminal"
dotnet run -c Release -- --bevel-build
dotnet publish -c Release
```

Or set `<BevelExportOnPublish>true</BevelExportOnPublish>` and run only `dotnet publish`. Run the published app as is.

- Run it in a non-Development environment. Bevel then serves the exported files, verified against `.bevel-output.json`.
- Set `PathBase` and call `app.UsePathBase(...)` if the app sits under a sub-path behind a reverse proxy.
- Map `/404.html` and call `app.UseStatusCodePagesWithReExecute("/404.html")` for a custom 404 page. Status-code pages keep the original status.
- Routes that need authorization are not exported unless you allow it, so they render live. See <xref:deploy/authorization>.

How the app answers requests is covered in <xref:deploy/dev-vs-production>.

## Related

- <xref:deploy/exporting>
- <xref:deploy/sub-paths>
- <xref:deploy/github-pages>
