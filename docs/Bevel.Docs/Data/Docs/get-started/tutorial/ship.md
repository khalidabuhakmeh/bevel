---
title: 7. Ship to GitHub Pages
seoTitle: "Deploy a Bevel site to GitHub Pages"
description: Export your site, host it under a repository sub-path, and publish it with a GitHub Actions workflow.
order: 7
since: "0.1"
---

In the last step, export the site as plain files and publish the output folder to GitHub Pages. You can host the same files
anywhere that serves static files.

```bash title="Terminal"
dotnet run -c Release -- --bevel-build
```

::: steps

### Export once by hand

Run the export command above. Bevel renders every page, writes it to `wwwroot/`, and exits. You should see
`index.html`, `schedule/index.html`, a folder for each session and speaker, and `calendar.ics`.

Preview the exported folder through a local HTTP server (opening `wwwroot/index.html` via `file://` breaks root-relative
links like `/css/site.css`):

```bash title="Terminal"
python3 -m http.server 8000 --directory wwwroot
```

Open `http://localhost:8000/`. Always export with `-c Release` so Debug-only drafts are excluded.
See <xref:content/drafts>.

### Add the path base

A GitHub *project* site lives at `https://you.github.io/bevel-conf/`, not at the root. Every link has to start with
`/bevel-conf`. The sample reads the prefix from an environment variable, so the same code works on your machine and in
CI. The sample also sets `SiteUrl`, the origin of the published site, from `BEVEL_SITE_URL`. The calendar feed uses it to write
absolute session links:

<<< @/samples/Bevel.Conference/Program.cs#pathbase {5-7} title="Program.cs"

Export with a path base:

```bash title="Terminal"
BEVEL_PATH_BASE=/bevel-conf \
BEVEL_SITE_URL=https://you.github.io \
    dotnet run -c Release -- --bevel-build
```

Open `wwwroot/schedule/index.html` and look at the links. Each link starts with `/bevel-conf/`. The files are not moved. Bevel
still writes `schedule/index.html`. You upload the folder to the `/bevel-conf/` location.

### Add a 404 page

A host shows its own bland error page for a URL that does not exist. Give visitors one that matches your site. Create
`Pages/NotFoundPage.razor`, an ordinary page with the shared layout:

<<< @/samples/Bevel.Conference/Pages/NotFoundPage.razor title="Pages/NotFoundPage.razor"

Two lines in `Program.cs` wire it up. The first re-runs the request against `/404.html` for any unknown URL and keeps
the 404 status while you run the site live — put it after `UseStaticFiles` and before `MapStatic`:

<<< @/samples/Bevel.Conference/Program.cs#not-found title="Program.cs"

The second exports the page as `404.html`. Add it before `app.Run()`:

<<< @/samples/Bevel.Conference/Program.cs#not-found-route title="Program.cs"

Export again. `wwwroot/404.html` now exists next to `index.html`. GitHub Pages serves a root `404.html` for every
unknown URL on your site.

### Add the workflow

Create `.github/workflows/pages.yml`:

```yaml title=".github/workflows/pages.yml"
name: Pages

on:
    push:
        branches: [ main ]
    workflow_dispatch:

permissions:
    contents: read
    pages: write
    id-token: write

concurrency:
    group: pages
    cancel-in-progress: true

jobs:
    build:
        runs-on: ubuntu-latest
        env:
            DOTNET_NOLOGO: true
            DOTNET_CLI_TELEMETRY_OPTOUT: true
            DOTNET_gcServer: 0
            # Serve under https://<user>.github.io/<repo>/
            BEVEL_PATH_BASE: /${{ github.event.repository.name }}
            BEVEL_SITE_URL: >-
                https://${{ github.repository_owner }}.github.io
        steps:
            -   uses: actions/checkout@v4
            -   uses: actions/setup-dotnet@v4
                with:
                    dotnet-version: 10.0.x
            -   name: Export the site
                run: dotnet run -c Release -- --bevel-build
            -   uses: actions/upload-pages-artifact@v3
                with:
                    path: wwwroot

    deploy:
        needs: build
        runs-on: ubuntu-latest
        environment:
            name: github-pages
            url: ${{ steps.deployment.outputs.page_url }}
        steps:
            -   id: deployment
                uses: actions/deploy-pages@v4
```

The workflow installs .NET, runs the export with the path base set from the repository name, uploads `wwwroot`, and
deploys it. If your project is not in the repository root, add `working-directory` to the export step and point `path`
at that project's `wwwroot`.

### Turn on Pages

In your repository, open **Settings → Pages**. Under **Build and deployment**, set **Source** to **GitHub Actions**.
Push to `main`. The workflow runs, and the deploy job prints your site's URL.
:::

## Check the live site

Open `https://<you>.github.io/<repo>/`. You should see the finished site: speakers, schedule, session pages and a
calendar link that works. A made-up address such as `/nope` shows your 404 page.

<Screenshot Src="/img/tutorial/not-found-light.png" Dark="/img/tutorial/not-found-dark.png" Alt="The exported 404 page in the site design: the headline Nothing at this address, a line saying the page is not on the program, and two buttons, See the schedule and Back to the home page." Caption="Step 7: the 404 page, exported as 404.html. GitHub Pages serves it for any unknown address." />

## Troubleshooting

Check the symptom below if your deployed site behaves unexpectedly:

- **Links go to the wrong place.** The path base is missing or has no leading slash. The path base must look like `/repo`.
- **Missing styles.** The stylesheet link did not use `Links.Asset`. Use `Links.Asset("/css/site.css")`.
- **A hand-written `href="/about"` does not work.** Bevel does not rewrite hand-written links in your markup. Use
  `Links.To<AboutPage>()`, or `Links.Route("/about")` for a route without a page.
- **The export fails with "no MapStatic route".** A `Links.To` or `Links.Route` call points at a route you did not map.
  Fix the link or add the route.
- **CS8974 when you build.** You wrote `href="@Links.To<HomePage>()"`. Add parentheses:
  `href="@(Links.To<HomePage>())"`.

Next: <xref:get-started/tutorial/next>.
