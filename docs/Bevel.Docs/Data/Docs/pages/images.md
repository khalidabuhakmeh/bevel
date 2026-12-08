---
title: Add images next to content
description: Register an asset folder so images beside your Markdown are served live and copied into the export.
order: 6
since: "0.1"
---

Images that sit beside your Markdown need to be served live and copied into the export. Register their folder once and both happen.


```csharp title="Program.cs"
builder.AddBevel(options =>
{
    options.AssetFolders.Add(new(
        "Data/Posts",
        "/posts",
        "*.png",
        "*.jpg",
        "*.svg",
        "*.webp"));
});
```

```text
Data/Posts/my-post/index.md      -> page at /posts/my-post     (the folder is the slug)
Data/Posts/my-post/diagram.svg   -> file at /posts/my-post/diagram.svg
```

Put images in the post's folder and register the folder once. To serve responsive WebP versions of them, see <xref:extensions/bevel-images>.

## How asset folders work

`BevelOptions.AssetFolders` is a list of `BevelAssetFolder(Source, RequestPath, params Patterns)`.

- `Source` is relative to the content root (or absolute). `RequestPath` starts with `/` (a trailing `/` is dropped). Neither includes `PathBase`.
- At least one pattern is required. There is no default, so `index.md` and `.cs` files are never published.
- Patterns are file globs. They match at any depth (a pattern without `/` gets `**/`) and ignore case.
- Only files that match are served. Everything else, hidden files and directory listings are `404`.
- Asset folders are not data. The prebuild never reads them.

## Live and exported behavior

- **Live.** Bevel serves the folder with static-file middleware that it adds after your pipeline, in every environment. `UsePathBase` and Bevel pages come first. Content types follow `UseStaticFiles`. The source folder is the source of truth.
- **Export.** Bevel copies each match to `<output>/<RequestPath>/<relative path>` and never prefixes the path base. It records the files in `.bevel-output.json`, so Bevel removes them when you delete the source. They count in `BevelExportResult.AssetsCopied` and in the "assets" figure in the export log and stats.

## Fix validation and collision errors

Bevel validates folders at startup and on export. The source must exist, patterns must not contain `..`, and the source must not overlap the web root.

A collision fails the export before anything is written. The message names both sides:

- an asset and a page route,
- two assets,
- an asset and a `wwwroot` file.

Paths that differ only by case follow the same rule as routes.

Bevel never follows symbolic links (or Windows reparse points), whether a file or any directory below the source. Linked files get `404`, are not exported, and the export logs each skipped link once. The source folder itself may be a link. This rule is specific to asset folders, not a blanket ban across the project; see the [symlink policy and export trust boundary](xref:deploy/exporting#symlinks-are-scoped-not-globally-banned).

## Rewrite relative image URLs

By default, a page at `/posts/my-post` has no trailing slash. A browser resolves `![x](diagram.svg)` to `/posts/diagram.svg`, which is wrong. Hosts that redirect to `/posts/my-post/` (GitHub Pages) make it work. Bevel's own server does not, unless you set <xref:BevelOptions.TrailingSlash> :since[0.11] to `Always`. Then every Bevel link ends in `/` and Bevel redirects the other form.

To be safe everywhere, and under `PathBase` or `FlatHtml`, rewrite relative image URLs in the component that renders your Markdown:

```csharp
// html: the rendered post; slug: the post's slug; links: ISiteLinks
static string RewriteImages(
    string html,
    string slug,
    ISiteLinks links) =>
    System.Text.RegularExpressions.Regex.Replace(
        html,
        "(<img[^>]*?\\ssrc=\")(?![a-z]+:|/)([^\"]+)\"",
        m => m.Groups[1].Value
            + links.Asset("/posts/" + slug + "/")
            + m.Groups[2].Value + "\"");
```

The `Bevel.Markdown` package does this for you. Pass `AssetBase` to `<MarkdownContent>`; the sample blog calls `Md.RenderAsync(post.RawMarkdown, new BevelMarkdownRenderOptions { AssetBase = assetBase })` in its post page:

<<< @/samples/Bevel.SampleBlog/Pages/PostPage.razor

> [!NOTE]
> **Why it works this way.** Requiring patterns means a folder full of content can never leak. You list what to publish, and Bevel publishes only that.

## Related

- <xref:BevelOptions.AssetFolders>
- <xref:pages/links>
- <xref:deploy/exporting>
