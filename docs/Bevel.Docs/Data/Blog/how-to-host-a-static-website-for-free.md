---
title: How to host a static website for free (and deploy it from .NET)
description: Compare free static website hosting on GitHub Pages, Cloudflare Pages, Netlify, Azure, Firebase, Render, and AWS, and deploy one .NET Bevel export.
seoTitle: "How to Host a Static Website for Free with .NET | Bevel"
date: 2026-12-25
tags:
  - Deployment
  - Hosting
  - ASP.NET Core
  - Static Sites
---

You can host a static website for free on [GitHub Pages](https://pages.github.com/), [Cloudflare Pages](https://pages.cloudflare.com/), [Netlify](https://www.netlify.com/), [Azure Static Web Apps](https://learn.microsoft.com/en-us/azure/static-web-apps/overview), [Firebase Hosting](https://firebase.google.com/products/hosting), or [Render](https://render.com/docs/static-sites) without running a server or installing Node.js. If you build with ASP.NET Core and [Bevel](xref:get-started/quickstart), you export one folder of plain HTML, CSS, and assets from `dotnet` and upload that exact output to any host on this list.

## Export one folder, deploy anywhere

Every static host wants the same artifact: a directory of pre-rendered files. With Bevel, one Release command renders every mapped Razor page into `dist` and copies your `wwwroot` assets alongside it:

```bash title="Terminal"
dotnet run -c Release --no-launch-profile -- --bevel-build dist
```

Adding `--no-launch-profile` prevents `Properties/launchSettings.json` from flipping the environment to `Development`, which would keep draft pages in the export. See [Export your site](xref:deploy/exporting) for manifest checks, asset exclusions, and post-export hooks.

Before you upload `dist`, check three settings that every host cares about:

1. **The output folder.** Point the host at `dist` (or whatever directory you passed to `--bevel-build`).
2. **The base path.** Leave <xref:BevelOptions.PathBase> empty for root domains and custom domains. Set it only when the site lives under a sub-path such as `/repo`. See [Host under a sub-path](xref:deploy/sub-paths).
3. **404s and trailing slashes.** Map a root `404.html` page so unknown URLs render cleanly, and match <xref:BevelOptions.TrailingSlash> to the host so links and canonical URLs avoid extra 301 redirects.

```csharp title="Program.cs"
builder.AddBevel(options =>
{
    options.SiteUrl = "https://example.com";
    options.TrailingSlash = BevelTrailingSlash.Always;
});
```

Setting `TrailingSlash` to `Always` matches directory-index hosts such as GitHub Pages, Netlify, and S3 website endpoints. For the full host-by-host slash matrix, see [Trailing slashes](xref:deploy/other-hosts#trailing-slashes).

<Screenshot Src="/img/blog/free-static-hosts-flow-light.png" Dark="/img/blog/free-static-hosts-flow-dark.png" Alt="Flow diagram showing a Bevel ASP.NET Core project compiled once with --bevel-build into a dist/ folder containing index.html, 404.html, css/, js/, img/, sitemap.xml, optional _headers and CNAME files, and staticwebapp.config.json, then deployed unchanged to GitHub Pages, Cloudflare Pages, Netlify, Azure SWA, Firebase Hosting, or Render at $0/month." Caption="Build once with dotnet and ship the same dist/ folder to any free static host." />

## Free static website hosts compared

Most modern static hosts give you HTTPS, a custom domain, and global CDN caching at \$0/month for small and mid-sized sites. Pick the row that matches your repo, team, and compliance needs.

| Host | Free tier cost | Custom domain + HTTPS | Commercial use | Deploy flow | Best fit |
| --- | --- | --- | --- | --- | --- |
| GitHub Pages | \$0/month | Yes | Public docs / open source | GitHub Actions artifact | Open-source docs, personal sites, project pages |
| Cloudflare Pages | \$0/month | Yes | Yes | GitHub Actions / Wrangler CLI | Fast global edge, blogs, marketing sites |
| Netlify | \$0/month | Yes | Yes (usage-capped) | CLI, Git, or drag-and-drop | Previews, forms, optional serverless endpoints |
| Azure Static Web Apps | \$0/month (100 GB/sub, 250 MB, 2 domains) | Yes | Limited (Free has no SLA) | GitHub Actions (`skip_app_build`) | .NET teams already on Azure |
| Firebase Hosting | \$0/month (Spark plan) | Yes | Yes (usage-capped) | Firebase CLI (`firebase deploy`) | Teams already using Firebase or Google Cloud |
| Render | \$0/month | Yes | Yes (usage-capped) | Git or CI-built publish dir | Simple static sites beside Render services |
| AWS S3 + CloudFront | Pay-as-you-go (Free Tier applies initially) | With CloudFront | Yes | `aws s3 sync` CLI | Existing AWS infrastructure and IAM governance |

> [!NOTE]
> Free-tier bandwidth, storage, and build-minute quotas change frequently. Verify current limits on each provider's pricing page before launching a high-traffic production site. Converting large PNGs to responsive WebP with [Bevel.Images](xref:extensions/bevel-images) keeps your export small on any cap.

## How to host a static website on GitHub Pages

GitHub Pages is the fastest free option when your repository already lives on GitHub. This docs site (`getbevel.dev`) is itself hosted on GitHub Pages—you can inspect the [Bevel repository on GitHub](https://github.com/khalidabuhakmeh/bevel) and its live [`.github/workflows/docs.yml` deploy workflow](https://github.com/khalidabuhakmeh/bevel/blob/main/.github/workflows/docs.yml). In **Settings → Pages**, set **Source** to **GitHub Actions**, then run `dotnet run -c Release -- --bevel-build dist` in CI and upload `dist` with `actions/upload-pages-artifact`.

```yaml title=".github/workflows/pages.yml (export step)"
- name: Export static site
  run: dotnet run -c Release --no-launch-profile \
    -- --bevel-build dist
  env:
    BEVEL_PATH_BASE: ""
    DOTNET_gcServer: 0
```

Keep `BEVEL_PATH_BASE` empty for user sites (`you.github.io`) or custom domains (drop a `CNAME` file in `wwwroot/`). For project sites served at `https://you.github.io/repo/`, pass `BEVEL_PATH_BASE: /repo` and read it in `Program.cs`. Copy the complete workflow from [Publish to GitHub Pages](xref:deploy/github-pages).

### Is GitHub Pages only for static sites?

Yes. GitHub Pages serves only static files (HTML, CSS, JavaScript, images, and downloadable assets). It does not run server-side code, ASP.NET Core controllers, or databases.

If you need site search without a server, add [Bevel.Pagefind](xref:extensions/bevel-pagefind) so Bevel builds a client-side search index during export. If a page needs contact forms, comments, or authenticated APIs, send those requests to a separate hosted API or form endpoint.

## How to host a static website on Cloudflare Pages

Cloudflare Pages hosts plain static folders on Cloudflare's global edge with no server runtime and straightforward commercial terms. Because Cloudflare's built-in build image does not ship every .NET SDK version, export `dist` in GitHub Actions and push the finished folder directly with Wrangler:

```bash title="Terminal"
npx wrangler pages deploy dist --project-name my-bevel-site
```

Cloudflare Pages serves a root `404.html` automatically. When you enable fingerprinted assets in Bevel, add a `wwwroot/_headers` file so Cloudflare caches hashed files for a year:

```text title="wwwroot/_headers"
/css/*
  Cache-Control: public, max-age=31536000, immutable
/js/*
  Cache-Control: public, max-age=31536000, immutable
/fonts/*
  Cache-Control: public, max-age=31536000, immutable
```

Bevel copies `wwwroot/_headers` straight into `dist/` during export. See [Cache fingerprinted assets](xref:deploy/other-hosts#cache-fingerprinted-assets) for details.

## How to host a static website on Netlify

Netlify works well when you want deploy previews on every pull request, simple custom headers, or a quick drag-and-drop upload of `dist/`. Run the export in CI (or locally) and publish the folder with the Netlify CLI:

```bash title="Terminal"
netlify deploy --prod --dir=dist
```

Netlify serves a root `404.html` automatically and honors the same `wwwroot/_headers` file shown above. Set `TrailingSlash = BevelTrailingSlash.Always` in `Program.cs` to match Netlify's default Pretty URLs behavior.

### Is Netlify only for static sites?

No. Netlify started as a static host and still excels at serving plain exported folders, but it also supports serverless functions, edge functions, and built-in form handling.

For a pure Bevel site, you do not need those extras. Export HTML from .NET and upload `dist/`. Turn on functions or forms only when a single page needs dynamic submission handling without spinning up a full ASP.NET Core backend.

## How to host a static website on Azure, Firebase, Render, and Google Cloud

When your organization already standardizes on a major cloud vendor, deploying the same `dist/` folder keeps billing, IAM, and DNS in one place. Pick the section matching your provider.

### Azure Static Web Apps

Azure Static Web Apps gives you a \$0/month Free plan with 100 GB of bandwidth per subscription, 250 MB of storage, two custom domains, and free TLS certificates. Skip Azure's Node-based Oryx builder by running `dotnet` yourself in GitHub Actions and passing `skip_app_build: true` with `app_location: "./dist"`.

Add a `wwwroot/staticwebapp.config.json` file so Azure rewrites unknown paths to `/404.html`:

```json title="wwwroot/staticwebapp.config.json"
{
  "responseOverrides": {
    "404": { "rewrite": "/404.html", "statusCode": 404 }
  }
}
```

When you need an enterprise SLA (99.95%) or Microsoft Entra ID authentication, the Standard plan is \$9/month per app. Read [Azure Static Web Apps pricing and zero-Node .NET deployment](/blog/azure-static-web-apps-pricing-dotnet/) for the complete Free vs. Standard breakdown and GitHub Actions YAML.

### Firebase Hosting and Google Cloud

If your team already uses Firebase, drop a short `firebase.json` at the repo root pointing to `dist`, then deploy from CI or your terminal:

```json title="firebase.json"
{
  "hosting": {
    "public": "dist",
    "ignore": ["firebase.json", "**/.*", "**/node_modules/**"]
  }
}
```

```bash title="Terminal"
firebase deploy --only hosting
```

If you prefer raw Google Cloud without Firebase, upload `dist/` to a Google Cloud Storage bucket configured for static website hosting and place Cloud CDN with a load balancer in front for HTTPS and custom domains.

### Render

Render offers a free Static Site service with automatic TLS certificates and custom domains. Export `dist` in GitHub Actions and publish the artifact, or use a Render build environment that installs the .NET 10 SDK and runs `dotnet run -c Release --no-launch-profile -- --bevel-build dist` with `dist` as the publish directory.

## How to host a static website on AWS (S3)

Amazon S3 is not flat-free forever, though small sites often cost pennies a month once any AWS Free Tier allowance ends. Use S3 when your company already manages DNS in Route 53, IAM policies, and CloudFront distributions in AWS.

Sync the exported folder to your bucket:

```bash title="Terminal"
aws s3 sync dist s3://your-bucket --delete
```

Enable static website hosting on the bucket with `index.html` as the index document and `404.html` as the error document, then put CloudFront in front to serve HTTPS on your custom domain. Set `TrailingSlash = BevelTrailingSlash.Always` so links match S3's directory-index redirects.

## Pick the right host for your .NET site

If you still have to choose today, use this short checklist:

<Screenshot Src="/img/blog/free-host-decision-guide-light.png" Dark="/img/blog/free-host-decision-guide-dark.png" Alt="Decision guide mapping four .NET scenarios to recommended hosts and key Bevel settings: Open-source docs to GitHub Pages (PathBase + TrailingSlash.Always), Commercial blog or site to Cloudflare or Netlify (wwwroot/_headers + 404.html), Azure enterprise org to Azure SWA (skip_app_build + config.json), and Hybrid with live APIs to ASP.NET Core app (BevelExportOnPublish = true)." Caption="Match your scenario to a host and the one Bevel setting that matters most." />

- **Open-source docs or personal project:** Use **GitHub Pages**. Zero extra accounts, pinned GitHub Actions, and custom domains with HTTPS.
- **Commercial blog, landing page, or product catalog:** Use **Cloudflare Pages** or **Netlify** for fast global edge delivery, clean headers, and generous free usage tiers.
- **Microsoft / enterprise .NET team:** Use **Azure Static Web Apps** (Free for staging/docs, \$9/month Standard for Entra ID auth and SLA).
- **Hybrid site with live APIs or sign-in pages:** Host the ASP.NET Core app itself with `<BevelExportOnPublish>true</BevelExportOnPublish>` so Bevel serves pre-rendered static pages beside your dynamic endpoints. See [Static vs. dynamic websites for .NET teams](/blog/static-vs-dynamic-website-dotnet/).

## Next steps

Because Bevel compiles your pages to plain files, switching hosts later is a CI change rather than a rewrite.

- Build your first site with the [Bevel quickstart](xref:get-started/quickstart).
- Read [Export your site](xref:deploy/exporting) and [Host on other platforms](xref:deploy/other-hosts) for nginx, IIS, and fingerprinting details.
- Check the [Azure Static Web Apps pricing guide](/blog/azure-static-web-apps-pricing-dotnet/) if you are moving off App Service.
- Looking for a project to deploy? Browse [14 static site examples to build in 2027](/blog/2027-the-year-of-static-sites/).
- Planning a static-first migration or docs portal for a .NET team? See [Bevel services](/services/) or open a thread in [GitHub Discussions](https://github.com/khalidabuhakmeh/bevel/discussions).
