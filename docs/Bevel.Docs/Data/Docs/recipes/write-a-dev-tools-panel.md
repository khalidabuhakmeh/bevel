---
title: Write a dev tools panel
description: Add your own panel to the Bevel dev tools toolbar, page and JSON API by implementing IBevelDevToolsPanel and registering it with one call.
order: 10
since: "0.7"
label: Advanced
labelTone: ink
---

Add a panel to the dev tools when you want a site-specific number, such as a word count. You write one class and register it.

<Since Version="0.7" />

```csharp title="WordCountPanel.cs"
public sealed class WordCountPanel : IBevelDevToolsPanel
{
    public string Id => "mysite.words";
    public string Title => "Words";
    public int Order => 600;
    public DevToolsPanelScope Scope => DevToolsPanelScope.Page;

    public ValueTask<DevToolsPanelResult> GetAsync(
        DevToolsContext context, CancellationToken ct)
    {
        var path = DevToolsText.Safe(context.PagePath);
        var type = DevToolsText.Safe(context.Route?.PageType);
        return ValueTask.FromResult(DevToolsPanelResult.Ok(
            "ready",
            new DevToolsKeyValueBlock(
            [
                new DevToolsKeyValueRow("Page", path),
                new DevToolsKeyValueRow("Page type", type)
            ])));
    }
}
```

```csharp title="Program.cs" nocompile
builder.Services.AddBevelDevToolsPanel<WordCountPanel>();
```

With the interface implemented, the panel shows up in the toolbar, on the `/_bevel` page and in the JSON API
(<xref:help/dev-tools>) with no other change. Panels are only created in the Development environment, never in
production or during an export.

## Steps

Four steps build a panel: implement the interface, pick where it shows, return a result, register it.

::: steps

### Implement the interface

`IBevelDevToolsPanel` has five members. `Id` must be lowercase, namespaced and match `^[a-z0-9]+(\.[a-z0-9-]+)+$`, such
as `mypackage.status`. A panel with an invalid or duplicate id is ignored. `Order` sorts ascending; the core panels use
0 to 90 and packages use 300 and up.

### Pick a scope

`Scope` decides where the panel appears.

| Scope  | Shown in                                                             |
|--------|----------------------------------------------------------------------|
| `Site` | The `/_bevel` page and the `site` API. `context.PagePath` is `null`. |
| `Page` | The toolbar, the page view and the `page` API.                       |
| `Both` | Everywhere. Check `context.PagePath` to tell them apart.             |

### Return a result

`DevToolsPanelResult` has a `Status`, a `Freshness`, an optional `Summary` and `Count` for the toolbar badge, and a list
of blocks. `DevToolsPanelResult.Ok(summary, blocks)` and `DevToolsPanelResult.Unavailable(message)` cover the common
cases.

### Register it

Call `AddBevelDevToolsPanel<T>()` on your services. A package calls it from its own `AddMyPackage()` method. Calling it
twice for the same type does nothing.
:::

## What a result can contain

You return data, never markup. Bevel renders it the same way in the toolbar and on the page.

| Part        | Values                                                                                                                                                                                                               |
|-------------|----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------|
| `Status`    | `Ok`, `Info`, `Warning`, `Error`, `Unavailable`. Sets the dot color.                                                                                                                                                 |
| `Freshness` | `Live` (default), `LastExport` (also set `AsOf`), `Unknown`.                                                                                                                                                         |
| Block       | `DevToolsKeyValueBlock`, `DevToolsTableBlock`, `DevToolsBadgeListBlock`, `DevToolsTextBlock`, `DevToolsLinkListBlock`, `DevToolsCodeBlock`, `DevToolsItemListBlock`, `DevToolsImageBlock`, `DevToolsImageGridBlock`. |
| Tone        | `Neutral`, `Success`, `Info`, `Warning`, `Error` for badges and cells.                                                                                                                                               |
| Table cell  | `DevToolsCell.Plain`, `Mono`, `Link(text, href)` and `Badge(text, tone)`.                                                                                                                                            |
| Item list entry | `DevToolsItem(Title, Badge?, Code?, Text?, Meta?, Link?)`. |
| Image | `DevToolsImageBlock(Src, Alt, Width?, Height?, Caption?)`, or `DevToolsImageGridBlock` for a grid of `DevToolsImage` thumbnails. |

### Stacked items

Use `DevToolsItemListBlock` for a list of findings. Each entry is stacked: a header row with a badge, a mono code and a
link on the right, then the title in mono, a short sentence and a muted mono detail line. It never scrolls sideways, so
it fits the narrow toolbar card. Keep URLs out of `Text` and pass them as `Link`.

```csharp title="Findings.cs" nocompile
new DevToolsItemListBlock(
[
    new DevToolsItem(
        Title: "dateModified",
        Badge: new DevToolsBadge("warning", DevToolsTone.Warning),
        Code: "BEVEL121",
        Text: "Missing recommended property.",
        Meta: "Article · #article",
        Link: new DevToolsLink("Guide", "https://example.com/g"))
])
```

In the toolbar, every `DevToolsTableBlock` is also stacked, one `Label: value` pair per line, so a wide table never
overflows the card. The `/_bevel` page keeps real tables.

### Images

`DevToolsImageBlock` shows a lazy-loaded thumbnail. Clicking it opens the image full size in a new tab. If the image
can't load, the card shows a short message and a link to the URL. `Src` must be a site-relative path such as
`/og/hello.png`. An absolute URL, `//host`, `javascript:` or `data:` source is dropped, because the dev tools only load
images from your own site (`img-src 'self'`). Pass `Width` and `Height` so the card reserves the space while the image
loads.

```csharp title="CardPreview.cs" nocompile
new DevToolsImageBlock(
    "/og/hello.png", "Social card", 1200, 630)
```

### The head of the page

`DevToolsPageHeadBlock` adds a value read from the active page to the toolbar header, using `Variant`: `Meta`
shows the page's head tags with SEO checks, and `SocialImage` shows the card the page emits as `og:image`. The block
carries no data. The toolbar reads the page's head in your browser, from the current DOM, and nothing it reads is sent
to the server or the JSON API. The `/_bevel` page shows a short sentence in its place. Use it in a panel with page
scope.

```csharp title="HeadPanel.cs" nocompile
return new DevToolsPanelResult
{
    Status = DevToolsPanelStatus.Info,
    Summary = "From the page",
    Blocks =
    [
        new DevToolsPageHeadBlock(
            DevToolsPageHeadVariant.SocialImage)
    ]
};
```

### The item of the page

`DevToolsContext.Item` is the item the matched route renders, for example the blog post of `/posts/hello`. `DevToolsContext.Item` is `null`
for a site request and for a route without an item. Copy out the plain values you want to show — Bevel never serializes
or renders the raw item directly:

```csharp title="ItemSummaryPanel.cs" nocompile
public sealed class ItemSummaryPanel : IBevelDevToolsPanel
{
    public string Id => "mysite.item";
    public string Title => "Item";
    public int Order => 605;
    public DevToolsPanelScope Scope => DevToolsPanelScope.Page;

    public ValueTask<DevToolsPanelResult> GetAsync(
        DevToolsContext context, CancellationToken ct)
    {
        var kind = DevToolsText.Safe(
            context.Item?.GetType().Name ?? "none");
        return ValueTask.FromResult(DevToolsPanelResult.Ok(
            kind,
            new DevToolsKeyValueBlock(
                [new DevToolsKeyValueRow("Model type", kind)])));
    }
}
```

### Full site-scoped example

This `Scope.Site` panel returns a table with a warning badge and a link:

```csharp title="LinksPanel.cs"
public sealed class LinksPanel : IBevelDevToolsPanel
{
    public string Id => "mysite.links";
    public string Title => "Links";
    public int Order => 610;
    public DevToolsPanelScope Scope => DevToolsPanelScope.Site;

    public ValueTask<DevToolsPanelResult> GetAsync(
        DevToolsContext context, CancellationToken ct)
    {
        var table = new DevToolsTableBlock(
            ["Check", "State", "Docs"],
            [
                [
                    DevToolsCell.Plain("Canonical URL"),
                    DevToolsCell.Badge(
                        "missing", DevToolsTone.Warning),
                    DevToolsCell.Link("guide", "/help/dev-tools/")
                ]
            ]);

        return ValueTask.FromResult(new DevToolsPanelResult
        {
            Status = DevToolsPanelStatus.Warning,
            Summary = "1 issue",
            Count = 1,
            Blocks = [table]
        });
    }
}
```

## Rules

- **Return no secrets.** No environment variables, configuration values, connection strings, tokens, absolute file paths
  or content bodies. Panels are visible to anyone who can open the dev tools.
- **Sanitize at the source.** Bevel sanitizes every string and link before it leaves the process, but you still sanitize
  your own values. `DevToolsText.Safe(value)` escapes control characters and cuts long text.
  `DevToolsText.SafeMultiline` keeps line breaks for code blocks. `DevToolsUrl.Sanitize(url)` keeps only an absolute
  `http` or `https` URL without credentials, query or fragment. `DevToolsUrl.SanitizeLink(href)` also accepts a
  site-relative path. Links that are neither are dropped.
- **Keep it fast.** Bevel cancels `GetAsync` after `PanelTimeout` (2 seconds by default) and shows the panel as failed
  with [[BEVEL129]]. Pass the cancellation token to every async call. Do the work in `GetAsync`, never in the
  constructor.
- **Read, never write.** A panel must not change state. Every value read by the panel should be cheap to read again.
- **Use scoped services if you need them.** Bevel creates a fresh DI scope for each dev tools request and resolves your
  panel in it.
- **A failing panel is safe.** If yours throws, only your panel shows an error.

## Test a panel

Call `GetAsync` directly. The context needs a service provider and, for a page panel, a path.

```csharp title="WordCountPanelTests.cs"
public static class WordCountPanelCheck
{
    public static async Task<DevToolsPanelResult> RunAsync()
    {
        var context = new DevToolsContext
        {
            Services = new ServiceCollection()
                .BuildServiceProvider(),
            PagePath = "/posts/hello"
        };
        return await new WordCountPanel()
            .GetAsync(context, CancellationToken.None);
    }
}
```

Check `Status`, `Summary` and the blocks you expect. Then run your site and open `/_bevel`, or call the API with `curl`,
to see the panel the way a reader does.

## Related

- <xref:help/dev-tools>
- <xref:reference/diagnostics>
