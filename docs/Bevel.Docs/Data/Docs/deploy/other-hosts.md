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

## Trailing slashes

:since[0.11] A host decides what `/about` and `/about/` do. Pick the <xref:BevelOptions.TrailingSlash> value that matches the host, so Bevel's links, canonical URLs and sitemap do not send visitors through a redirect. See <xref:pages/links#choose-a-trailing-slash-policy>.

| Host | `DirectoryIndex` (`x/index.html`) | `FlatHtml` (`x.html`) | Configurable |
| --- | --- | --- | --- |
| GitHub Pages | `/x` 301 to `/x/`, query kept. `/x/` is 200. | `/x` is 200. `/x/` is 404. | No |
| Netlify | `/x` 301 to `/x/` | `/x/` 301 to `/x` | Yes |
| Cloudflare Workers static assets | `auto-trailing-slash` gives the folder index a slash | files without a slash | Yes |
| Azure Static Web Apps | `trailingSlash: auto` gives folders a slash | files without a slash | Yes |

GitHub Pages behavior is not documented by GitHub. It was checked with `curl` against [this docs site](https://khalidabuhakmeh.github.io/bevel/). Test your deployment.

### Per host

- **Netlify.** [Pretty URLs](https://docs.netlify.com/build/post-processing/overview/) are on by default and switch with `pretty_urls` under `[build.processing.html]` in `netlify.toml`. A folder index at `/x` redirects with 301 to `/x/`, and a flat file at `/x/` redirects with 301 to `/x`. See the [Netlify support guide](https://answers.netlify.com/t/support-guide-how-can-i-alter-trailing-slash-behaviour-in-my-urls-will-enabling-pretty-urls-help/31191) (reviewed July 2025). <!-- spelling: allow -->
- **Cloudflare Pages.** [Cloudflare documents](https://developers.cloudflare.com/pages/configuration/serving-pages/) redirects from `/about/index.html` to `/about/` and from `/contact.html` to `/contact`. It does not document the status codes or what `/x` versus `/x/` does. Test your deployment.
- **Cloudflare Workers static assets.** Set `assets.html_handling` to `auto-trailing-slash` (default: files without a slash, folder index with one), `force-trailing-slash`, `drop-trailing-slash` or `none`. Redirects are 307. See [HTML handling](https://developers.cloudflare.com/workers/static-assets/routing/advanced/html-handling/).
- **Azure Static Web Apps.** Set `trailingSlash` in `staticwebapp.config.json` to `always`, `never` or `auto` (folders get a slash, files do not). Redirects are 301. When omitted, there are no redirects. See [the configuration reference](https://learn.microsoft.com/en-us/azure/static-web-apps/configuration#trailing-slash).
- **Vercel.** Set [`trailingSlash`](https://vercel.com/docs/project-configuration/vercel-json#trailingslash) to `true` or `false` in `vercel.json`. Redirects are 308. When omitted, there is no redirect. `FlatHtml` needs [`cleanUrls: true`](https://vercel.com/docs/project-configuration/vercel-json#cleanurls) to serve `/x`.
- **Amazon S3.** The [website endpoint](https://docs.aws.amazon.com/AmazonS3/latest/userguide/IndexDocumentSupport.html) answers `/x` with a 302 to `/x/` when `x/index.html` exists. It has no `.html` fallback, so use `DirectoryIndex`. With CloudFront in front of an S3 REST origin, a [CloudFront Function that appends `/index.html`](https://docs.aws.amazon.com/AmazonCloudFront/latest/DeveloperGuide/example-function-add-index.html) is a rewrite, not a redirect.
- **nginx.** [`try_files $uri $uri/ =404;`](https://nginx.org/en/docs/http/ngx_http_core_module.html#try_files) gives a directory request without a slash a 301 to `/x/`. The `try_files $uri $uri/index.html $uri.html =404;` line above returns 404 for `/x/` with `FlatHtml`, because it tries `/x/.html`. To drop the slash, add a [rewrite](https://nginx.org/en/docs/http/ngx_http_rewrite_module.html#rewrite), which returns 301 and keeps the query string:

```nginx
rewrite ^/(.+)/$ /$1 permanent;
```

### ASP.NET Core without the option

[Endpoint routing matches both forms](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/url-rewriting). `RouteOptions.AppendTrailingSlash` only changes generated URLs. For Bevel pages, set `TrailingSlash` and Bevel redirects for you. For your other endpoints, use `UseRewriter`. Both rules keep the path base and the query string:

```csharp title="Program.cs" nocompile
// Strip the slash
var strip = new RewriteOptions()
    .AddRedirect(@"^(.+?)/+$", "$1", 301);

// Add the slash (skips the root and anything with a dot)
var add = new RewriteOptions()
    .AddRedirect(@"^((?:.*/)?[^./]+)$", "$1/", 301);

app.UseRewriter(strip); // or add
```

Use one of them, not both.

### Which value to pick

- The host redirects to `/x/` (GitHub Pages with `DirectoryIndex`): use `Always`.
- The host strips the slash: use `Never`.
- You do not know, or the host does not redirect: keep `Default`.
- `Always` works with `DirectoryIndex` only. With `FlatHtml`, startup fails with [[BEVEL137]].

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
