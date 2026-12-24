---
title: Dev tools
description: See build info, routes, data, diagnostics and package status in a toolbar, on a /_bevel page and as JSON while you run your Bevel site in Development.
order: 3
since: "0.7"
---

While you work, the dev tools show what Bevel found: routes, datasets, diagnostics and build details. They are on by
default in Development, so start your site as usual.

```bash title="Terminal"
dotnet watch
```

Open any page of your site. A toolbar sits at the bottom. Open `http://localhost:5000/_bevel` (use the URL and port
printed by your app) for the full page. Nothing to install or register.

<Since Version="0.7" />

Dev tools only run in the Development environment, only answer requests from your own machine, and never touch the
exported site. They are read-only.

<Screenshot Src="/img/dev-tools/toolbar-collapsed-light.png" Dark="/img/dev-tools/toolbar-collapsed-dark.png" Alt="A blog post page with the compact Bevel dev toolbar centered along the bottom. It shows the Bevel gem and short commit hash, five panel icon buttons with colored status dots and a count of 2 on Structured data, and utility icons for opening /_bevel, moving, and hiding the bar." Caption="The compact dev toolbar on a blog post. Each icon opens a tab in the shared inspector card." />

## What each panel shows

Every panel has an id. You use it in the JSON API and in links.

| Panel                                      | What it shows                                                                                                                                                                                                                                                                                                                                                                                                       |
|--------------------------------------------|---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------|
| Build<br>`bevel.build`                     | **Page and site.** Commit, branch, tag, dirty state, versions and the repository link. See <xref:content/build-info>.                                                                                                                                                                                                                                                                                               |
| Routes<br>`bevel.routes`                   | **Page and site.** The route that matched this page, or every route with its template, component, item type and export state.                                                                                                                                                                                                                                                                                       |
| Data<br>`bevel.data`                       | **Site.** Each dataset with its kind, item count, files and load time. See <xref:help/what-bevel-processed>.                                                                                                                                                                                                                                                                                                        |
| Config<br>`bevel.config`                   | **Site.** Environment, `SiteUrl`, `PathBase`, output style and the dev tools options. Never your configuration values.                                                                                                                                                                                                                                                                                              |
| Last export<br>`bevel.export`              | **Site.** The summary of your last `--bevel-build`: when, files written, size, warnings.                                                                                                                                                                                                                                                                                                                            |
| Diagnostics<br>`bevel.diagnostics`         | **Page and site.** A status line for every panel, so one glance shows what needs attention.                                                                                                                                                                                                                                                                                                                         |
| Structured data<br>`structureddata.report` | **Page and site.** Issues the validator found, by code and property. A page that rendered with nothing to fix says so; a page you have not opened yet says *Not checked yet*. On a page, the toolbar also lists the page's own head tags (title, description, canonical, Open Graph, Twitter and JSON-LD) with SEO checks, read from the current DOM in your browser. Needs <xref:extensions/bevel-structureddata>. |
| Search index<br>`pagefind.index`           | **Page and site.** Whether the development Pagefind index exists, how old it is and how many pages it holds. Needs <xref:extensions/bevel-pagefind>.                                                                                                                                                                                                                                                                |
| Social cards<br>`socialcards.card`         | **Page and site.** The card the page actually emits as `og:image`, read from the current DOM in your browser and shown inline, with the page's mapping, route pattern and URL when a mapping covers it. Click the image to open it full size in a new tab. The site view shows a grid of up to 24 cards. Needs <xref:extensions/bevel-socialcards>.                                                                 |

You can add your own panels. See <xref:recipes/write-a-dev-tools-panel>.

## The toolbar

The toolbar appears on every HTML page your app serves in Development. It starts collapsed.

- **Compact icon buttons.** Each panel is an icon button with a colored status dot, a count badge when the count is
  greater than zero, and a tooltip showing its title and summary.
- **Tabbed inspector.** Select any icon (or the short commit hash) to open a shared card above the bar with tabs for
  every panel's full name. Select the active icon again, or press `Esc`, to close it.
- **Actions.** Extensions can add interactive buttons to the bar through `IBevelDevToolsAction`, such as the **Edit**
  toggle from <xref:extensions/bevel-editor>.
- **Open the full page.** The open-in-page icon (`↗`) and the *Open /_bevel* link in the card go to
  `/_bevel/routes?path=...` for the page you are on.
- **Move.** The arrows button cycles the toolbar between left, center and right.
- **Hide and restore.** The minus button hides the toolbar to a small *Bevel* tab. Press `Alt+Shift+B` to hide or show
  it from the keyboard.
- **Light and dark.** The toolbar follows your system color scheme.

Your choices (hidden and position) are stored in your browser's `localStorage` under `bevel.devtools.toolbar`. They
never leave your machine.

<Screenshot Src="/img/dev-tools/toolbar-structured-data-light.png" Dark="/img/dev-tools/toolbar-structured-data-dark.png" Alt="The Structured data card open above the toolbar. Two warnings are stacked. Each has a warning badge, the code BEVEL121 and a Guide link on the first line, the property name in monospace, a short message and the node, for example Article · #article." Caption="The Structured data card. Each issue is stacked, with a Guide link, so nothing scrolls sideways." />

Cards never scroll sideways. The toolbar shows every table as stacked *Label: value* lines, and findings as stacked
items. The `/_bevel` page keeps real tables.

<Screenshot Src="/img/dev-tools/toolbar-social-cards-light.png" Dark="/img/dev-tools/toolbar-social-cards-dark.png" Alt="The Social cards card open above the toolbar. The social card of the post is shown as an image at the top, followed by the mapping, the route pattern, the card URL and its size of 1200 by 630 pixels." Caption="The Social cards card shows the real card of the page, then where it comes from." />

Click an image, such as a social card, to open it full size in a new tab. The image is shown inline, so you can check it
without leaving the page. If it can't load, the card shows a short message and a link to the image URL. Images load only
from your own site.

<Screenshot Src="/img/dev-tools/toolbar-search-index-light.png" Dark="/img/dev-tools/toolbar-search-index-dark.png" Alt="The Search index card open above the toolbar. It says the index is present, shows its directory, when it was built, its age, the Pagefind version and the number of indexed pages." Caption="The Search index card shows the development Pagefind index, which is a snapshot of your last export." />

The toolbar renders inside a shadow root so its styles never collide with your page CSS, and it carries
`data-pagefind-ignore` so search never indexes it.

## The full page

Open `/_bevel` for every site-wide panel on one page, with a list of panels on the left. Open
`/_bevel/routes?path=/posts/hello` for one page: the matched route and every panel that applies to a page. The header
has a *Back to site* or *Back to page* link.

- Link to a panel with its anchor, such as `/_bevel#panel-bevel-routes` or `/_bevel#panel-structureddata-report`. Dots
  in the panel ID become dashes.
- Long tables have a filter box.
- Each panel header shows a freshness chip.

| Chip          | Meaning                                                                    |
|---------------|----------------------------------------------------------------------------|
| `LIVE`        | Read from the running app just now.                                        |
| `LAST EXPORT` | Read from the last export, so it can be out of date. The panel shows when. |
| `UNKNOWN`     | Bevel cannot tell how current the data is.                                 |

<Screenshot Src="/img/dev-tools/page-light.png" Dark="/img/dev-tools/page-dark.png" Alt="The /_bevel page. A dark header reads Bevel dev tools with a Development badge. A list of panels sits on the left. The main column holds the Build, Routes, Data, Config, Last export, Diagnostics, Structured data, Search index and Social cards panels, one after another." Caption="The full /_bevel page with every panel of the sample blog." />

<Screenshot Src="/img/dev-tools/routes-page-light.png" Dark="/img/dev-tools/routes-page-dark.png" Alt="The page view for /posts/getting-started-with-bevel. A banner names the page. Below it are the matched route, build, routes, diagnostics, structured data, search index and social cards panels." Caption="The page view at /_bevel/routes?path=/posts/getting-started-with-bevel." />

## The JSON API for agents and CI

The same data is available as JSON under `/_bevel/api/v1`. The API is `GET` only and requires the header
`X-Bevel-DevTools: 1` (without it, you get `404`), which prevents cross-origin browser scripts from calling it.

::: tabs

### List panels

```bash title="Terminal"
curl -s -H "X-Bevel-DevTools: 1" \
  http://localhost:5000/_bevel/api/v1/panels
```

### Site panels

```bash title="Terminal"
curl -s -H "X-Bevel-DevTools: 1" \
  http://localhost:5000/_bevel/api/v1/site
```

### One page

```bash title="Terminal"
curl -s -H "X-Bevel-DevTools: 1" \
  "http://localhost:5000/_bevel/api/v1/page?path=/posts/hello"
```

### One panel

```bash title="Terminal"
curl -s -H "X-Bevel-DevTools: 1" \
  "http://localhost:5000/_bevel/api/v1/panels/structureddata.report\
?path=/posts/hello"
```

:::

| Endpoint                      | Returns                                                                           |
|-------------------------------|-----------------------------------------------------------------------------------|
| `/_bevel/api/v1/panels`       | The registered panels: id, title, order and scope.                                |
| `/_bevel/api/v1/site`         | Every site-scoped panel with its data.                                            |
| `/_bevel/api/v1/page?path=/x` | Every page-scoped panel for a path. `path` is required; a bad path returns `400`. |
| `/_bevel/api/v1/panels/{id}`  | One panel. Add `?path=/x` for page data. An unknown id returns `404`.             |

A response looks like this (trimmed). Dates are UTC. `status` is one of `ok`, `info`, `warning`, `error` or
`unavailable`. `freshness` is `live`, `lastExport` or `unknown`. A table cell has a `kind` of `text`, `code`, `link` or
`badge`. The real response has more fields (`asOf`, `title`) that this example leaves out.

```json title="GET /_bevel/api/v1/panels/structureddata.report?path=/posts/hello" nocompile
{
    "schemaVersion": 1,
    "generatedAt": "2026-12-04T13:27:02.432193+00:00",
    "environment": "Development",
    "path": "/posts/hello",
    "route": {
        "path": "/posts/hello",
        "isPage": true,
        "contentType": "text/html",
        "isExported": true,
        "pageType": "PostPage",
        "itemType": "BlogPost"
    },
    "panels": [
        {
            "id": "structureddata.report",
            "title": "Structured data",
            "order": 300,
            "scope": "both",
            "status": "warning",
            "freshness": "live",
            "summary": "2 warning(s)",
            "count": 2,
            "blocks": [
                {
                    "kind": "itemList",
                    "items": [
                        {
                            "title": "dateModified",
                            "badge": {
                                "text": "warning",
                                "tone": "warning"
                            },
                            "code": "BEVEL121",
                            "text": "Missing recommended property.",
                            "meta": "Article · #article",
                            "link": {
                                "text": "Guide",
                                "href": "https://example.com/guide"
                            }
                        }
                    ]
                }
            ]
        }
    ]
}
```

Block kinds are `keyValues`, `table`, `badges`, `text`, `links`, `code`, `image`, `imageGrid` and `itemList`. An `image`
has a site-relative `src`, an `alt` and optional `width`, `height` and `caption`. An `itemList` has `items`, each with
`title`, `badge`, `code`, `text`, `meta` and `link`. Read `kind` before you read the other fields.

### Version policy

Every response carries `schemaVersion`. It is `1`. New fields can appear in version 1, so ignore fields you do not know.
Renaming or removing a field, or changing its meaning, raises the version and the path (`/api/v2`). Check`schemaVersion`
in scripts and fail loudly on a value you do not know.

### Use it in CI or with an agent

Start the app, wait for it, then read the panel you care about. This fails the step when any panel for the home page
reports an error:

```bash title="Terminal"
curl -fs -H "X-Bevel-DevTools: 1" \
  "http://localhost:5000/_bevel/api/v1/page?path=/" \
  | jq -e '[.panels[] | select(.status == "error")] | length == 0'
```

> [!NOTE]
> The API only answers in the Development environment. A CI job that runs `dotnet run` with
> `ASPNETCORE_ENVIRONMENT=Development` can use it. A published or exported site has no API.

## Strict CSP sites

The toolbar is one `<script type="module">` tag that Bevel adds before `</body>`. If your site sends a
`Content-Security-Policy` with `script-src` and a nonce, the browser blocks a tag without it. You have two choices.

**Share your nonce.** Bevel reads `HttpContext.Items["csp-nonce"]` and adds it to the tag. Set that item in your own
middleware.

```csharp title="Program.cs" nocompile
app.Use(async (context, next) =>
{
    var bytes = RandomNumberGenerator.GetBytes(16);
    var nonce = Convert.ToBase64String(bytes);
    context.Items["csp-nonce"] = nonce;
    context.Response.Headers.ContentSecurityPolicy =
        $"default-src 'self'; script-src 'self' 'nonce-{nonce}'";
    await next();
});
```

**Place the tag yourself.** Turn automatic injection off and add `<BevelDevTools />` to your layout. It renders nothing
outside Development, during an export, or for a peer or host that is not allowed. Pass your nonce with `Nonce`.

```csharp title="Program.cs"
builder.AddBevel(options => options.DevTools.Toolbar = false);
```

```razor title="Components/Layout/MainLayout.razor" nocompile
<BevelDevTools Nonce="@nonce" />

@code {
    // Read the nonce your own middleware created for this request.
    private string? nonce;
}
```

The `/_bevel` page has its own strict policy and never needs your nonce. Learn more about nonces on
MDN: [Content Security Policy](https://developer.mozilla.org/en-US/docs/Web/HTTP/Guides/CSP) and the [
`nonce` attribute](https://developer.mozilla.org/en-US/docs/Web/HTML/Reference/Global_attributes/nonce).

## Security model

Dev tools are locked down by default:

- **Development only:** never registered or served in Production or during `--bevel-build` (exported HTML is
  byte-for-byte identical).
- **Loopback only:** requests from non-loopback addresses or non-`localhost` `Host` headers return `404`.
- **Read-only and sanitized:** only `GET`/`HEAD` are allowed, and panels never expose environment variables,
  configuration values, connection strings or absolute paths.

For the full threat model (DNS-rebinding defenses, CORS preflight blocking, Shadow DOM scoping and response headers),
see <xref:reference/security#dev-tools-security-model>. Bevel logs [[BEVEL127]] once at startup with the dev tools
address.

### Options

Set options on `BevelOptions.DevTools` (<xref:BevelOptions.DevTools>).

```csharp title="Program.cs"
builder.AddBevel(options =>
{
    options.DevTools.Enabled = true;
    options.DevTools.Toolbar = true;
    options.DevTools.LiveReload = true;
    options.DevTools.DisableBrowserCache = true;
    options.DevTools.Path = "/_bevel";
    options.DevTools.PanelTimeout = TimeSpan.FromSeconds(2);
});
```

| Option                | Default   | What it does                                                                                                |
|-----------------------|-----------|-------------------------------------------------------------------------------------------------------------|
| `Enabled`             | `true`    | Turns the toolbar, the page and the API on or off in Development.                                           |
| `Toolbar`             | `true`    | Injects the toolbar into HTML pages. Set it to `false` to use `<BevelDevTools />` or only the page and API. |
| `LiveReload`          | `true`    | Watches `Data/`, `bevel.json`, `wwwroot/`, asset folders and minified CSS and pushes updates via `/_bevel/live`. |
| `DisableBrowserCache` | `true`    | Sends `Cache-Control: no-store` on successful `GET`/`HEAD` responses without an explicit `Cache-Control`.   |
| `Path`                | `/_bevel` | Where dev tools live, relative to `PathBase`. Letters, digits, `-`, `_`, `.` and `~` only.                  |
| `AllowRemote`         | `false`   | Accepts requests from machines other than yours. Logs [[BEVEL128]].                                         |
| `AllowedHosts`        | none      | Extra `Host` names for `AllowRemote`, such as `my-box.local` or `*.dev.example`. Ports are ignored.         |
| `PanelTimeout`        | 2 seconds | How long one panel may take before it shows as failed.                                                      |

### Reach dev tools from a container

When your app runs in a container, requests come from another address and get a `404`. If you cannot run on the host,
allow it on purpose and name the hosts you use:

```csharp title="Program.cs"
builder.AddBevel(options =>
{
    options.DevTools.AllowRemote = true;
    options.DevTools.AllowedHosts.Add("my-box.local");
});
```

> [!WARNING]
> `AllowRemote` lets anyone who can reach the port and sends an allowed `Host` read your build and route data. Use it
> only on a network you trust, and never together with a server bound to a public address. See [[BEVEL128]]. To choose
> which addresses Kestrel listens on,
> see [Kestrel endpoints](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/servers/kestrel/endpoints). A
> wildcard Kestrel address listens on all IPv4 and IPv6 interfaces.

## Turn dev tools off

```csharp title="Program.cs"
builder.AddBevel(options => options.DevTools.Enabled = false);
```

With `Enabled = false` there is no toolbar, no page and no API. To keep the page and API but not the toolbar, set
`Toolbar = false`.

## Troubleshooting

Dev tools run only while you develop. Find your symptom below.

### The toolbar does not show

Check these in order:

1. **The environment is not Development.** Dev tools never run elsewhere. Start with `dotnet run` or
   `dotnet watch`, or set `ASPNETCORE_ENVIRONMENT=Development`. (With `WebApplication.CreateBuilder`,
   `DOTNET_ENVIRONMENT` overrides `ASPNETCORE_ENVIRONMENT` if both are set.)
2. **The request is not from your machine.** A phone or container gets no toolbar. See `AllowRemote` above.
3. **The `Host` is not allowed.** Open the site as `localhost` or `127.0.0.1`, not through a tunnel or a custom name, or
   add the name to `AllowedHosts` with `AllowRemote`.
4. **The response is not HTML.** Bevel injects only into `text/html` responses with status 200 or 404. JSON, files and
   redirects are left alone.
5. **The response is compressed.** Bevel does not rewrite a response that has a `Content-Encoding`. In Development, turn
   response compression off, or use `Toolbar = false` and `<BevelDevTools />`.
6. **The toolbar is hidden.** Press `Alt+Shift+B`.
7. **A CSP blocks it.** See Strict CSP sites above.

### The API returns 404

You left out the `X-Bevel-DevTools: 1` header, the app is not in Development, the request is not allowed, or the path or
panel id is wrong. Add the header first.

### A panel says it failed

Open the Diagnostics panel. A panel that throws or takes longer than `PanelTimeout` is shown as failed, and Bevel
logs [[BEVEL129]] with the panel id. Raise `PanelTimeout`, or fix the panel.

### A panel says "last export"

The panel reads from a snapshot. Run `dotnet run -- --bevel-build --bevel-out obj/bevel/site-preview` to refresh the
last export and the development search index.

## Further reading

- [ASP.NET Core environments](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/environments)
- [Kestrel endpoints](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/servers/kestrel/endpoints)
- [Using shadow DOM](https://developer.mozilla.org/en-US/docs/Web/API/Web_components/Using_shadow_DOM) on MDN
- [Using custom elements](https://developer.mozilla.org/en-US/docs/Web/API/Web_components/Using_custom_elements) on MDN
- [Content Security Policy](https://developer.mozilla.org/en-US/docs/Web/HTTP/Guides/CSP) on MDN
- [DNS rebinding](https://wstg.owasp.org/latest/15-Client-side/19-DNS_Rebinding/)

## Related

- <xref:deploy/dev-vs-production>
- <xref:help/what-bevel-processed>
- <xref:help/troubleshooting>
- <xref:recipes/write-a-dev-tools-panel>
