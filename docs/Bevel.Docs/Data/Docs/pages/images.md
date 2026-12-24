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

<Screenshot Src="/img/pages/relative-image-trap-light.png" Dark="/img/pages/relative-image-trap-dark.png" Alt="Side-by-side comparison showing a relative diagram.svg returning 404 on /posts/my-post while Links.Asset with a leading slash resolves correctly on root, nested, and PathBase routes." Caption="Links.Asset avoids broken relative image paths on nested clean-URL routes." />

## How asset folders work

`BevelOptions.AssetFolders` is a list of `BevelAssetFolder(Source, RequestPath, params Patterns)`.

- `Source` is relative to the content root (or absolute). `RequestPath` starts with `/` (a trailing `/` is dropped). Neither includes `PathBase`.
- At least one pattern is required. There is no default, so `index.md` and `.cs` files are never published.
- Patterns are file globs. They match at any depth (a pattern without `/` gets `**/`) and ignore case.
- Only files that match are served. Unmatched paths, hidden files, and directory listings return `404`.
- Asset folders are not data. The prebuild never reads them.

## Live and exported behavior

- **Live.** Bevel serves the folder with static-file middleware that it adds after your pipeline, in every environment. `UsePathBase` and Bevel pages come first. Content types follow `UseStaticFiles`. The source folder is the source of truth.
- **Export.** Bevel copies each match to `<output>/<RequestPath>/<relative path>` and never prefixes the path base. It records the files in `.bevel-output.json`, so Bevel removes them when you delete the source. They count in `BevelExportResult.AssetsCopied` and in the "assets" figure in the export log and stats.

## Where should an image live?

| Use case | Put it in |
| --- | --- |
| Site logo, icons, shared UI graphics | `wwwroot/img/` |
| Diagrams or photos sitting beside each Markdown post | Registered `AssetFolder` (this page) |
| Responsive WebP/AVIF variants and light/dark pairs | <xref:extensions/bevel-images> |

## Fix validation and collision errors

Bevel validates asset folders at startup and before exporting:

- **Source folder missing:** create the directory or fix the relative path from the content root.
- **Pattern contains `..`:** keep patterns scoped inside the source folder.
- **Source overlaps `wwwroot`:** move co-located assets under `Data/` instead of the web root.
- **Path collision:** the error names both sides (two assets, an asset and a page route, or an asset and a `wwwroot` file). Rename the conflicting file or change `RequestPath`. Case-only differences count as collisions on case-insensitive hosts.

Bevel never follows symbolic links (or Windows directory junctions) below the configured source folder, though the source folder itself may be a link. See <xref:reference/security#symlink-policy>.

## Rewrite relative image URLs

By default, `/posts/my-post` has no trailing slash, so a browser resolves `![x](diagram.svg)` to `/posts/diagram.svg` (404) instead of `/posts/my-post/diagram.svg`.

**Best fix (`Bevel.Markdown`):** pass `AssetBase` to `<MarkdownContent>` (or `BevelMarkdownRenderOptions.AssetBase`) so every relative image resolves cleanly under any `PathBase`, `FlatHtml`, or trailing-slash policy. The sample blog does this in `PostPage.razor`:

<<< @/samples/Bevel.SampleBlog/Pages/PostPage.razor

**Alternative (trailing slash):** set <xref:BevelOptions.TrailingSlash> :since[0.11] to `BevelTrailingSlash.Always` so links end in `/` and requests without a slash redirect.

**Fallback (custom Markdown renderer):** if you do not use `Bevel.Markdown`, rewrite relative `<img src>` attributes in C#:

```csharp title="Services/ImageRewriter.cs" nocompile
// html: rendered post; slug: post slug; links: ISiteLinks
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

## Related

- <xref:BevelOptions.AssetFolders>
- <xref:pages/links>
- <xref:deploy/exporting>
