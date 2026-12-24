---
title: Badges
description: Show off your Bevel site with 90s-style "Built with Bevel" badges, buttons, banners and a webring. Copy a snippet and ship it.
order: 1
since: "0.5"
ogImage: /img/badges-social-card.png
---

Show where your site came from with a "Built with Bevel" badge. Copy the markup, point it at the image, and you are done. Want decals for your laptop? See <xref:community/stickers>.


```html title="Footer.html"
<a href="https://getbevel.dev/">
  <img src="/img/badges/built-with.gif"
       width="88" height="31" alt="Built with Bevel">
</a>
```

Bevel includes 14 badges in paper, ink, and citrine: 88×31 buttons, a banner, a webring, a Navigator throbber, and two larger modern footer badges.

## Pick a badge

Most badges come in two versions. The animated one is a `.gif`. The still one is a `.png`, for pages that should stay calm.

### Footer badges

Larger and modern. Use `footer-light` on light pages and `footer-dark` on dark ones.

**Animated**

<img src="/img/badges/footer-light.gif" width="232" height="64" alt="Built with Bevel, light footer badge">
<img src="/img/badges/footer-dark.gif" width="232" height="64" alt="Built with Bevel, dark footer badge">

**Still**

<img src="/img/badges/footer-light@2x.png" width="232" height="64" alt="Built with Bevel, light footer badge">
<img src="/img/badges/footer-dark@2x.png" width="232" height="64" alt="Built with Bevel, dark footer badge">

### 88×31 buttons

The classic size. Put a few in a row.

**Animated**

<img src="/img/badges/built-with.gif" width="88" height="31" alt="Built with Bevel">
<img src="/img/badges/powered-by.gif" width="88" height="31" alt="Powered by Bevel">
<img src="/img/badges/bevel-now.gif" width="88" height="31" alt="Bevel Now! 0.5, with a meteor shower over the Bevel planet">
<img src="/img/badges/hot-off-the-build.gif" width="88" height="31" alt="Hot off the build!">
<img src="/img/badges/razor-in.gif" width="88" height="31" alt="Razor in, HTML out">
<img src="/img/badges/visitor-counter.gif" width="88" height="31" alt="Visitor counter reading 000001">

**Still**

<img src="/img/badges/built-with@2x.png" width="88" height="31" alt="Built with Bevel">
<img src="/img/badges/powered-by@2x.png" width="88" height="31" alt="Powered by Bevel">
<img src="/img/badges/bevel-now@2x.png" width="88" height="31" alt="Bevel Now! 0.5">
<img src="/img/badges/hot-off-the-build@2x.png" width="88" height="31" alt="Hot off the build!">
<img src="/img/badges/razor-in@2x.png" width="88" height="31" alt="Razor in, HTML out">
<img src="/img/badges/visitor-counter@2x.png" width="88" height="31" alt="Visitor counter reading 000001">
<img src="/img/badges/build-ok@2x.png" width="88" height="31" alt="dotnet build: build ok">
<img src="/img/badges/plain-html@2x.png" width="88" height="31" alt="100% plain HTML">
<img src="/img/badges/best-viewed@2x.png" width="88" height="31" alt="Best viewed with any browser">

### Banners and webrings

Wide graphics for site headers, footers, or a group of linked Bevel sites.

**Animated**

<img src="/img/badges/never-under-construction.gif" width="468" height="60" alt="Never under construction. It's static. It was finished at compile time.">

**Still**

<img src="/img/badges/never-under-construction@2x.png" width="468" height="60" alt="Never under construction. It's static. It was finished at compile time.">
<img src="/img/badges/webring@2x.png" width="264" height="31" alt="Previous, Bevel webring, next">

### Navigator

In memory of the Netscape Navigator throbber. A beveled **b** stands on a planet, the gem rises like a sun, and meteors fall while your page loads. A static page arrives already loaded. The `bevel-now` button above uses the same graphic, in memory of the Netscape Now! button.

**Animated**

<img src="/img/badges/navigator.gif" width="88" height="88" alt="Bevel Navigator: a serif b on a planet under a meteor shower, with the Bevel gem rising">

**Still**

<img src="/img/badges/navigator@2x.png" width="88" height="88" alt="Bevel Navigator: a serif b on a planet, with the Bevel gem rising">

All badge files above sit in `img/badges/` on this site.

## Copy a badge

Right-click any badge above to save it, or download the 1x/2x/GIF files directly from `https://getbevel.dev/img/badges/{name}.{ext}` (see the [file list](#files) below). Save the file into your own `wwwroot/img/badges/` folder so your static site owns its assets.

### HTML

A static badge has 1x and 2x PNGs. Use `srcset` so sharp screens get the sharp one.

```html title="Footer.html"
<a href="https://getbevel.dev/">
  <img src="/img/badges/build-ok.png"
       srcset="/img/badges/build-ok.png 1x,
               /img/badges/build-ok@2x.png 2x"
       width="88" height="31" alt="dotnet build: build ok">
</a>
```

An animated badge uses the GIF. The GIF is drawn at 2x pixel size, so always set `width` and `height` to the 1x size.

```html title="Footer.html"
<a href="https://getbevel.dev/">
  <img src="/img/badges/footer-light.gif"
       width="232" height="64" alt="Built with Bevel">
</a>
```

### Markdown

Markdown images cannot set a size. Use the HTML above when the size matters, or this Markdown snippet for a quick link:

```markdown title="README.md"
[![Built with Bevel][badge]][bevel]

[badge]: /img/badges/built-with.png
[bevel]: https://getbevel.dev/
```

### Razor

In a Bevel site, save the file as `wwwroot/img/badges/built-with.gif` and use `Links.Asset` so the path follows your path base:

```razor title="Components/Footer.razor"
<a href="https://getbevel.dev/">
  <img src="@Links.Asset("/img/badges/built-with.gif")"
       width="88" height="31" alt="Built with Bevel">
</a>
```

## Files

Every badge has a still version: `{name}.png` (1x) and `{name}@2x.png` (2x). Most also have an animated `{name}.gif`.

| Name | Size (1x) | Still | Animated |
| --- | --- | --- | --- |
| `footer-light` | 232x64 | `.png`, `@2x.png` | `.gif` (gem glint) |
| `footer-dark` | 232x64 | `.png`, `@2x.png` | `.gif` (gem glint) |
| `built-with` | 88x31 | `.png`, `@2x.png` | `.gif` (gem glint) |
| `powered-by` | 88x31 | `.png`, `@2x.png` | `.gif` (gem glint) |
| `bevel-now` | 88x31 | `.png`, `@2x.png` | `.gif` (meteor shower) |
| `hot-off-the-build` | 88x31 | `.png`, `@2x.png` | `.gif` (twinkling sparkles) |
| `razor-in` | 88x31 | `.png`, `@2x.png` | `.gif` (blinking cursor) |
| `visitor-counter` | 88x31 | `.png`, `@2x.png` | `.gif` (rolling counter) |
| `never-under-construction` | 468x60 | `.png`, `@2x.png` | `.gif` (marching caution tape) |
| `build-ok` | 88x31 | `.png`, `@2x.png` | none |
| `plain-html` | 88x31 | `.png`, `@2x.png` | none |
| `best-viewed` | 88x31 | `.png`, `@2x.png` | none |
| `webring` | 264x31 | `.png`, `@2x.png` | none |
| `navigator` | 88x88 | `.png`, `@2x.png` | `.gif` (meteor shower) |

> [!TIP]
> The `visitor-counter` badge is a joke. A static page shows every visitor the same number, so everyone is visitor 000001.

## Related

- <xref:community/stickers>
- <xref:help/faq>
