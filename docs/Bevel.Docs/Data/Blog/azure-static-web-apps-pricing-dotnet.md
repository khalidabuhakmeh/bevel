---
title: Azure Static Web Apps pricing and zero-Node .NET deployment
description: Understand Azure Static Web Apps Free vs. Standard pricing, avoid the App Service billing trap, and deploy ASP.NET Core static sites with zero Node.js.
seoTitle: Azure Static Web Apps Pricing & Zero-Node .NET Deployment — Bevel
date: 2026-12-22
tags:
  - Azure
  - Deployment
  - ASP.NET Core
  - Pricing
---

If you run a .NET docs site, marketing site, or internal portal on [Azure App Service](https://learn.microsoft.com/en-us/azure/app-service/overview), you are paying for idle compute around the clock. [Azure Static Web Apps](https://learn.microsoft.com/en-us/azure/static-web-apps/overview) replaces that server bill with globally distributed static hosting for \$0 or \$9 a month, and you do not need [Node.js](https://nodejs.org/) or JavaScript in your build pipeline to use it.

## What is Azure Static Web Apps?

Azure Static Web Apps (SWA) is Microsoft's managed hosting service for static HTML, CSS, JavaScript, and images. It includes a global edge network, free TLS certificates, custom domains, and pull-request staging environments.

Most tutorials assume you are deploying a [React](https://react.dev/), [Angular](https://angular.dev/), or [Blazor WebAssembly](https://learn.microsoft.com/en-us/aspnet/core/blazor/hosting-models#blazor-webassembly) app through Azure's [Oryx](https://github.com/microsoft/Oryx) build container. SWA only needs a folder of static files. If your CI pipeline hands it pre-rendered HTML from `dotnet`, SWA serves those files from the edge with no server runtime.

## Azure Static Web Apps pricing: Free vs. Standard

[Azure Static Web Apps pricing](https://azure.microsoft.com/en-us/pricing/details/app-service/static/) has two tiers per app.

| Feature | Free plan | Standard plan |
| --- | --- | --- |
| Base monthly cost | \$0 / app | \$9 / app |
| Included bandwidth | 100 GB / subscription | 100 GB / app (\$0.20 / GB overage) |
| Custom domains | 2 (free SSL) | 5 (free SSL) |
| App storage limit | 250 MB | 500 MB |
| Staging environments | 3 | 10 |
| Custom authentication | Not included | Included (Entra ID, OpenID Connect) |
| Enterprise SLA | None | 99.95% |
| Bring Your Own Functions / API | Not included | Supported |

For a personal blog, open-source docs site, or prototype, the Azure Static Web Apps Free plan costs \$0. You get two custom domains, automatic HTTPS, and 100 GB of bandwidth per subscription.

For production company sites, internal portals behind [Microsoft Entra ID](https://learn.microsoft.com/en-us/entra/fundamentals/whatis) (or [OpenID Connect](https://openid.net/developers/how-connect-works/)), or anything that requires an SLA, the Standard plan is \$9 per app per month. A Basic or Standard App Service Plan typically starts around \$55–\$75/month per instance before scaling or staging slots.

## Where Azure Static Web Apps bills grow

Static hosting itself is cheap. Azure Static Web Apps costs climb when you attach a backend or enable add-ons you do not need.

- **Linking an App Service or Container App.** Standard SWA lets you attach a "Bring Your Own" backend ([Azure Functions](https://learn.microsoft.com/en-us/azure/azure-functions/functions-overview), App Service, or [Azure Container Apps](https://learn.microsoft.com/en-us/azure/container-apps/overview)). Azure bills those linked resources separately at their full compute rates. If your site still routes every page view through an ASP.NET Core App Service, you kept the App Service bill and added \$9 on top.
- **Enterprise-grade edge add-on.** The optional [Enterprise-grade edge](https://learn.microsoft.com/en-us/azure/static-web-apps/enterprise-edge) (powered by [Azure Front Door](https://learn.microsoft.com/en-us/azure/frontdoor/front-door-overview)) adds monthly charges well beyond the \$9 Standard base. Enable it only if you need WAF rules or dedicated Front Door routing.
- **Unoptimized media assets.** Heavy PNG screenshots and full-size hero images eat into the 250 MB / 500 MB app size cap and 100 GB bandwidth allowance. Converting images to responsive WebP at build time with [Bevel.Images](xref:extensions/bevel-images) shrinks asset weight before anything uploads to Azure.

> [!TIP]
> Move content pages, docs, landing pages, and catalogs to build-time static HTML first. Keep dynamic APIs isolated to the endpoints that require server state, such as checkout or authenticated writes. See [Static vs. dynamic websites for .NET teams](/blog/static-vs-dynamic-website-dotnet/) for a full breakdown of when to stay dynamic or go hybrid.

## Why .NET teams skip the Oryx Node build

By default, the [`Azure/static-web-apps-deploy`](https://github.com/Azure/static-web-apps-deploy) GitHub Action runs Microsoft's Oryx builder inside a container. Oryx looks for a `package.json`, installs Node, and tries to compile a frontend bundle. For a .NET team, that means slower CI runs, Node version drift, and build failures in a JavaScript toolchain you never wanted.

When you build your site with [Bevel](xref:get-started/quickstart), your pages are ordinary ASP.NET Core [Razor](https://learn.microsoft.com/en-us/aspnet/core/mvc/views/razor) components compiled with `dotnet`. Running `--bevel-build` exports plain HTML, CSS, responsive WebP images, social cards, and a static [Pagefind](https://pagefind.app/) search index into one output folder. You pass `skip_app_build: true` to Azure Static Web Apps and upload that folder directly.

<Screenshot Src="/img/blog/azure-swa-deploy-light.png" Dark="/img/blog/azure-swa-deploy-dark.png" Alt="Bar chart comparing monthly Azure hosting costs for a .NET site: App Service S1 at $75/mo, App Service B1 at $55/mo, Azure Static Web Apps Standard at $9/mo (down 88%), and Azure Static Web Apps Free at $0/mo (down 100%)." Caption="Monthly Azure hosting cost: App Service compute versus pre-rendered static HTML on Azure Static Web Apps." />

## Deploy a .NET static site with GitHub Actions

This workflow builds a Bevel site with the .NET SDK, exports static files to `artifacts/site`, and deploys to Azure Static Web Apps with no Node.js steps.

```yaml title=".github/workflows/azure-swa.yml"
name: Deploy to Azure Static Web Apps

on:
  push:
    branches: [main]
  pull_request:
    types: [opened, synchronize, reopened, closed]
    branches: [main]

jobs:
  build_and_deploy:
    if: github.event.action != 'closed'
    runs-on: ubuntu-latest
    steps:
      - uses: actions/checkout@v4

      - uses: actions/setup-dotnet@v4
        with:
          dotnet-version: "10.0.x"

      - name: Export static site
        run: |
          dotnet build -c Release --nologo
          ASPNETCORE_ENVIRONMENT=Production dotnet run -c Release \
            --no-build -- --bevel-build ./artifacts/site

      - name: Deploy to Azure Static Web Apps
        uses: Azure/static-web-apps-deploy@v1
        with:
          azure_static_web_apps_api_token: ${{ secrets.AZURE_SWA_TOKEN }}
          repo_token: ${{ secrets.GITHUB_TOKEN }}
          action: "upload"
          app_location: "./artifacts/site"
          skip_app_build: true
```

Put a [`staticwebapp.config.json`](https://learn.microsoft.com/en-us/azure/static-web-apps/configuration) file in `wwwroot/` so Bevel copies it into the export root for 404 rewrites and response headers.

```json title="wwwroot/staticwebapp.config.json"
{
  "responseOverrides": {
    "404": {
      "rewrite": "/404.html",
      "statusCode": 404
    }
  },
  "globalHeaders": {
    "X-Content-Type-Options": "nosniff",
    "Referrer-Policy": "strict-origin-when-cross-origin"
  }
}
```

For [GitHub Pages](https://pages.github.com/), [Cloudflare Pages](https://pages.cloudflare.com/), and [Netlify](https://www.netlify.com/) configs, see [deploying to other hosts](xref:deploy/other-hosts).

## Local testing: dotnet watch vs. the SWA CLI

During day-to-day authoring, you do not need the [Azure Static Web Apps CLI](https://azure.github.io/static-web-apps-cli/). Run [`dotnet watch`](https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-watch) and Bevel renders your Razor pages live as you edit Markdown, JSON, YAML, or `.razor` files.

```bash title="Terminal"
dotnet watch
```

When you want to verify `staticwebapp.config.json` routing rules, custom headers, or simulated Entra ID authentication before pushing, export the site and serve the static output with the SWA CLI:

```bash title="Terminal"
dotnet run -c Release -- --bevel-build ./artifacts/site
swa start ./artifacts/site
```

## Next steps

With Bevel, you stay in C#, Razor, and ASP.NET Core, compile your content into typed `ISiteData` at build time, and ship plain HTML to Azure Static Web Apps.

- Build your first site with the [Bevel quickstart](xref:get-started/quickstart).
- Read how [exporting static files](xref:deploy/exporting) works.
- Comparing .NET static site tools? Read [DocFX alternatives and C# static site generators in 2027](/blog/docfx-alternatives-dotnet-static-sites/).
- Planning a static-first migration for an ASP.NET Core docs or marketing site on Azure? Open a thread in [GitHub Discussions](https://github.com/khalidabuhakmeh/bevel/discussions) or reach out to [Khalid Abuhakmeh](https://khalidabuhakmeh.com).
