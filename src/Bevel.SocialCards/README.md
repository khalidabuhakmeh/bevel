# Bevel.SocialCards

> **Preview (pre-1.0):** work in progress. Optional Open Graph social card (1200×630 PNG) generation for [Bevel](https://khalidabuhakmeh.github.io/bevel/), rendered by the managed Meziantou WebPlatform engine (no browser required).

The package depends on `Meziantou.Framework.WebPlatform.Imaging` (pinned `[1.0.21]`) and its transitive packages (about 31 MB of managed assemblies). Core `Bevel` stays YamlDotNet-only.

## Authoring notes

- **Unsupported CSS.** The engine is not a browser. Declarations it cannot parse are dropped; Bevel logs `BEVEL108` (warning, fresh renders only) naming the stylesheet and the dropped properties. Keep designs to layout (flex), gradients, images, web fonts and custom properties. `-webkit-line-clamp` works. Avoid anything you cannot see in the rendered PNG.
- **Page margin.** The base CSS sets `html, body { margin: 0; padding: 0; overflow: hidden }`. A template with `IncludeBaseStyles => false` must do the same, or the card gets the default 8px body margin and a scrollbar.
- **Explicit background wins.** `o.Background`, `.WithBackground()` and a card's `Background` are emitted after every stylesheet as `--card-bg-image` (on `:root` and `.social-card`), so a stylesheet that re-declares `--card-bg-image` cannot hide it. With no background set, stylesheets and style presets keep their own.
- **Routes.** Route tokens bind to item properties. A catch-all must be the whole last segment (`/cards/{*Path}`); `{*Path}.png` is rejected at map time because ASP.NET Core routing does not allow a suffix on a catch-all. Put the extension in the item value (`Path = "guide/intro.png"`) or use a flat token (`/cards/{Slug}.png`).
- **Several mappings for one type.** `ForItem` and `<SocialCardMeta Item=... />` only consider mappings whose items contain the item and whose selector returns data. If more than one qualifies, name the mappings (`.WithName("hero")`) and pass `Mapping="hero"`, otherwise `BEVEL109`.
