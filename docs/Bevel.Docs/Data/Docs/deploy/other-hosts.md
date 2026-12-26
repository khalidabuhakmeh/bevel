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
- Compare Free vs. Standard tiers and see a zero-Node GitHub Actions workflow in the [Azure Static Web Apps pricing guide](/blog/azure-static-web-apps-pricing-dotnet/).
- Add a `staticwebapp.config.json` file for the 404 page:

```json title="wwwroot/staticwebapp.config.json"
{ "responseOverrides": { "404": { "rewrite": "/404.html" } } }
```

== Amazon S3
- Upload the folder:

```bash title="Terminal"
aws s3 sync dist s3://your-bucket --delete
```

- Turn on static website hosting. Set the index document to `index.html` and the error document to `404.html`.
- Put a CDN in front to serve HTTPS. Redirect rules for directories belong to the CDN or bucket settings.

== nginx
```nginx title="/etc/nginx/sites-available/mysite"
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

== IIS
- Point an IIS site at the exported `dist` folder, or host the ASP.NET Core app itself behind IIS.
- Add a `web.config` for the 404 page:

```xml title="wwwroot/web.config"
<configuration>
  <system.webServer>
    <httpErrors errorMode="Custom" existingResponse="Replace">
      <remove statusCode="404" />
      <error statusCode="404" path="/404.html"
             responseMode="ExecuteURL" />
    </httpErrors>
  </system.webServer>
</configuration>
```
:::

> [!NOTE]
> Settings and file names on hosts change. Check the host's documentation for the current option names. The three facts above stay the same.

## Choose an output style that matches the host

`DirectoryIndex` (default) writes `about/index.html`, and links look like `/about`. Most hosts serve that. If a host expects `.html` files, use `FlatHtml` (`about.html`, links like `/about.html`). See <xref:pages/links#choose-an-output-style>.

## Trailing slashes

:since[0.11] Hosts differ on whether folder pages (`about/index.html`) redirect `/about` to `/about/`. Match <xref:BevelOptions.TrailingSlash> to your host so links, canonical URLs and sitemaps avoid extra redirects. See <xref:pages/links#choose-a-trailing-slash-policy>.

| Host | Recommended `TrailingSlash` (`DirectoryIndex`) | Notes |
| --- | --- | --- |
| GitHub Pages | `Always` | Redirects `/x` to `/x/` with 301. |
| Netlify | `Always` (default Pretty URLs) | Configurable via `pretty_urls` in `netlify.toml`. |
| Cloudflare Pages / Workers | `Always` or `Default` | Configurable via `assets.html_handling` on Workers; test Pages deployments. |
| Azure Static Web Apps | `Always` or `Default` | Configurable via `trailingSlash` in `staticwebapp.config.json`. |
| Vercel | Match `trailingSlash` in `vercel.json` | `FlatHtml` needs `cleanUrls: true` to serve `/x`. |
| Amazon S3 website endpoint | `Always` | Redirects `/x` to `/x/`; use `DirectoryIndex`. |
| nginx / IIS / ASP.NET Core | `Default`, `Always` or `Never` | You control the server rules. |

- `Always` requires `DirectoryIndex` (using it with `FlatHtml` fails startup with [[BEVEL137]]).
- If you do not know what your host does, leave `TrailingSlash` at `Default`.
- On nginx, add `rewrite ^/(.+)/$ /$1 permanent;` if you want to strip trailing slashes with a 301.
- In ASP.NET Core, `TrailingSlash` handles redirects for Bevel pages automatically; use `app.UseRewriter(...)` only if you also need redirects on non-Bevel endpoints.

## Cache fingerprinted assets

:since[0.17] When <xref:BevelOptions.Fingerprinting> is enabled, tell your CDN to cache hashed asset folders for a year while keeping HTML revalidated.

::: tabs
### Netlify
```text title="wwwroot/_headers"
/css/*
  Cache-Control: public, max-age=31536000, immutable
/js/*
  Cache-Control: public, max-age=31536000, immutable
/fonts/*
  Cache-Control: public, max-age=31536000, immutable
```

== Cloudflare Pages
```text title="wwwroot/_headers"
/css/*
  Cache-Control: public, max-age=31536000, immutable
/js/*
  Cache-Control: public, max-age=31536000, immutable
/fonts/*
  Cache-Control: public, max-age=31536000, immutable
```
:::

GitHub Pages manages its own `Cache-Control` headers and ignores `_headers`. When you host the ASP.NET Core app itself, call `app.UseBevelAssetCaching()` instead (see <xref:deploy/dev-vs-production>).

## Host the ASP.NET Core app itself

Run the app instead of uploading files when the site lives next to live endpoints such as APIs or sign-in pages. Export first, then publish with the exported `wwwroot`:

```bash title="Terminal"
dotnet run -c Release -- --bevel-build
dotnet publish -c Release
```

Or set `<BevelExportOnPublish>true</BevelExportOnPublish>` and run only `dotnet publish`. For a sub-path behind a reverse proxy or a custom 404 page, configure the middleware before `MapStatic`:

```csharp title="Program.cs" nocompile
builder.AddBevel(o => o.PathBase = "/docs");

var app = builder.Build();
app.UsePathBase("/docs");
app.UseStaticFiles();
app.UseStatusCodePagesWithReExecute("/404.html");
app.MapStatic<NotFoundPage>("/404.html");
```

Run it in a non-Development environment so Bevel serves verified files from `.bevel-output.json`. Routes requiring authorization stay live unless you call `AllowStaticExport()` (<xref:deploy/authorization>).

How the app answers requests is covered in <xref:deploy/dev-vs-production>.

## Related

- <xref:deploy/exporting>
- <xref:deploy/sub-paths>
- <xref:deploy/github-pages>
- [Azure Static Web Apps pricing for .NET teams](/blog/azure-static-web-apps-pricing-dotnet/)
- [How to host a static website for free](/blog/how-to-host-a-static-website-for-free/)
