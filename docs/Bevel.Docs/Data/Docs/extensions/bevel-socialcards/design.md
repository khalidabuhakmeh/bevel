---
title: Design
description: Customize the look of a social card with your own Razor template and plain CSS, seven ready-made styles, your own background, and a custom renderer.
order: 3
since: "0.6"
---

Customize how your social cards look with a Razor template and plain CSS, pick one of the built-in styles, or supply
your own background image.

## Write your own template

Starter looks are in [Styles](#styles). To draw your own background,
see [Design your own background](#design-your-own-background).

The built-in `DefaultSocialCard` is a clean card with a title, description, footer, and tag chips. To change it, copy
the item template into your project:

```bash title="Terminal"
dotnet new bevel-socialcard -n SocialCard
dotnet new bevel-socialcard -n SocialCard --style blueprint
```

The template adds `Components/SocialCard.razor` and `wwwroot/cards/social-card.css`, and prints the registration lines.
See <xref:reference/templates>.

A template inherits `SocialCardComponent` and gets `Card`, `Layout`, `Dir`, `Asset(...)`, `FormatDate(...)`, and `IncludeBaseStyles`:

```razor title="Components/SocialCard.razor" nocompile
@inherits SocialCardComponent

<div class="social-card" dir="@Dir">
    <img src="@Asset("cards/logo.svg")" alt="" />
    <h1 class="social-card__title">@Card.Title</h1>
    @if (Layout.ShowDate && Card.Date is not null)
    {
        <p>@FormatDate(Card.Date, "d MMMM yyyy")</p>
    }
</div>
```

```csharp title="Program.cs" nocompile
builder.Services.AddBevelSocialCards(o =>
{
    o.UseTemplate<SocialCard>();
    o.Stylesheets.Add("cards/social-card.css");
});
```

| Member                     | What it gives you                                                                                 |
|----------------------------|---------------------------------------------------------------------------------------------------|
| `Card`                     | The merged `SocialCardData`.                                                                      |
| `Layout`                   | The merged layout with no `null` members. Use it instead of `Card.Layout`.                        |
| `Dir`                      | The resolved `auto`, `ltr` or `rtl`.                                                              |
| `Asset("cards/logo.svg")`  | A URL for a file under `wwwroot`. Use it so the file is tracked and its hash joins the cache key. |
| `FormatDate(date, format)` | Invariant-culture date text.                                                                      |
| `IncludeBaseStyles`        | Override to `false` for a fully custom design.                                                    |

`UseTemplate<T>()` and `AddTemplate<T>(name)` constrain `T` to `SocialCardComponent`. Passing any other type does not
compile. `AddTemplate` registers a name that cards select with `Template`. Names are case-insensitive. The reserved name
`default` means the site template, and using it or repeating a name fails with [[BEVEL105]]. An unknown name on a card
fails with [[BEVEL107]].

For your own fields on the data, inherit from `SocialCardComponent<TData>`.
See <xref:extensions/bevel-socialcards/usage#extra-data-on-your-cards>.

<<< @/docs/Bevel.Docs/Snippets/social-cards.md#plain-css render

A template with `IncludeBaseStyles => false` drops the package CSS and needs its own page reset, or the card gets the
default 8px body margin and a scrollbar. See the full <xref:extensions/bevel-socialcards/usage#a-hero-card-for-the-home-page> with its CSS and registration.

```razor title="Components/BareCard.razor" nocompile
@inherits SocialCardComponent
@code { protected override bool IncludeBaseStyles => false; }

<div class="bare-card" dir="@Dir">@Card.Title</div>
```

```css title="wwwroot/cards/bare.css"
html, body {
    margin: 0;
    padding: 0;
    overflow: hidden;
}
```

For fonts in other scripts and emoji, see <xref:extensions/bevel-socialcards/setup#fonts-and-other-scripts>.

## What the engine cannot do

The engine is not a browser. It drops a declaration it cannot parse, and Bevel reports it with [[BEVEL108]]. Keep
designs to flexbox, gradients, images, web fonts, and custom properties; `-webkit-line-clamp` works. Check the PNG
instead of trusting a browser preview.

## Replace the renderer

`ISocialCardRenderer` turns a resolved request into a PNG. The default renders your Razor template. Register your own to
draw cards another way, for example with a different library.

```csharp title="MyRenderer.cs" nocompile
public sealed class MyRenderer : ISocialCardRenderer
{
    public ValueTask<SocialCardResult> RenderAsync(
        SocialCardRequest request, CancellationToken ct = default)
    {
        byte[] png = Draw(request.Card.Title);
        return new(new SocialCardResult(png));
    }

    // Optional. Return the image inputs before drawing.
    public ValueTask<IReadOnlyList<string>?> GetCacheKeyAsync(
        SocialCardRequest request, CancellationToken ct = default)
        => new(new[] { request.Card.Title, "v1" });
}
```

`SocialCardRequest` carries the route, the merged card data (its derived type is preserved), the resolved options and
the services. `GetCacheKeyAsync` returns strings that identify every input of the image. If the key is unchanged since
the last run, Bevel reuses the stored PNG and skips `RenderAsync`. The default returns `null`, which means "never
cache". The renderer type, template, style, and size are always mixed into the key.

## Styles

```csharp title="Program.cs" nocompile
builder.Services.AddBevelSocialCards(o =>
{
    o.Style = SocialCardStyles.Blueprint;
});
```

Bevel.SocialCards ships seven starter styles. Each has an Open in builder link, so you can change its colors and fonts
live. Pick one with `o.Style`, or copy it into your project and edit it. Every image below is a real card drawn by the
package from the same sample data, so you can compare them side by side.

### Two ways to use a style

**A preset** is embedded in the package. Set `o.Style = SocialCardStyles.X` and you are done. Nothing to maintain, and
presets improve with Bevel updates. You cannot edit one.

**An editable copy** lives in your project. Run the item template with `--style`:

```bash title="Terminal"
dotnet new bevel-socialcard -n SocialCard --style blueprint
```

The command adds `Components/SocialCard.razor`, `wwwroot/cards/social-card.css`, `wwwroot/cards/style.css` and, for image styles,
`wwwroot/cards/background.png` (plus `@2x` and SVG where the style has them). Register all three yourself:

```csharp title="Program.cs" nocompile
builder.Services.AddBevelSocialCards(o =>
{
    o.UseTemplate<SocialCard>();
    o.Stylesheets.Add("cards/social-card.css");
    o.Stylesheets.Add("cards/style.css");
});
```

Do not also set `o.Style` when you use a copy. For image styles the copied `style.css` already points at
`cards/background.png`. Use `--style none` for the template without a style.

### How styles are built

A style is only a background plus CSS variables: `--card-bg`, `--card-text`, `--card-muted`, `--card-accent`, the chip
colors and the title weight. It never changes the markup. Art stays out of the text area described
in [Design your own background](#design-your-own-background). `blueprint`, `geometric` and `bevel` also set
`--card-padding-inline: 112px` so text sits further from the edge art.

The backgrounds are original work under the Bevel license. They contain no third-party images or fonts.

### Minimal light

The default look: white background, slate text, blue accent bar and soft blue chips.

<Screenshot Src="/img/social-card-styles/minimal-light.png" Alt="The minimal light style: a social card titled Build a fast static site with ASP.NET Core." Caption="The minimal-light style, drawn by Bevel.SocialCards." />

- **Assets:** None (CSS only).
- **Contrast:** Title 17.9:1, muted 7.6:1 (computed from the colors).
- **Preset:** `o.Style = SocialCardStyles.MinimalLight;`
- **Editable copy:** `dotnet new bevel-socialcard -n SocialCard --style minimal-light`
- **Try it:** [Open in builder](/extensions/bevel-socialcards/builder/#v=1&s=eyJzdHlsZSI6Im1pbmltYWwtbGlnaHQifQ)

### Minimal dark

Near-black navy background with light text and a lighter blue accent.

<Screenshot Src="/img/social-card-styles/minimal-dark.png" Alt="The minimal dark style: a social card titled Build a fast static site with ASP.NET Core." Caption="The minimal-dark style, drawn by Bevel.SocialCards." />

- **Assets:** None (CSS only).
- **Contrast:** Title 17.9:1, muted 10.4:1 (computed from the colors).
- **Preset:** `o.Style = SocialCardStyles.MinimalDark;`
- **Editable copy:** `dotnet new bevel-socialcard -n SocialCard --style minimal-dark`
- **Try it:** [Open in builder](/extensions/bevel-socialcards/builder/#v=1&s=eyJzdHlsZSI6Im1pbmltYWwtZGFyayJ9)

### Gradient

A diagonal gradient from indigo through violet to magenta, with white text and white chips. Good when you want color
without an image.

<Screenshot Src="/img/social-card-styles/gradient.png" Alt="The gradient style: a social card titled Build a fast static site with ASP.NET Core." Caption="The gradient style, drawn by Bevel.SocialCards." />

- **Assets:** None. The gradient is a CSS `linear-gradient` in `--card-bg-image`.
- **Contrast:** Worst case across the gradient: title 6.0:1 (white on magenta), muted 5.1:1.
- **Preset:** `o.Style = SocialCardStyles.Gradient;`
- **Editable copy:** `dotnet new bevel-socialcard -n SocialCard --style gradient`
- **Try it:** [Open in builder](/extensions/bevel-socialcards/builder/#v=1&s=eyJzdHlsZSI6ImdyYWRpZW50In0)

### Mesh

Deep indigo with soft, blurred color blobs pushed into the corners.

<Screenshot Src="/img/social-card-styles/mesh.png" Alt="The mesh style: a social card titled Build a fast static site with ASP.NET Core." Caption="The mesh style, drawn by Bevel.SocialCards." />

- **Assets:** `background.png` only. The blur does not export to SVG, so there is no vector source.
- **Contrast:** Measured worst pixel under the text: title 9.3:1, muted 7.0:1 or better.
- **Preset:** `o.Style = SocialCardStyles.Mesh;`
- **Editable copy:** `dotnet new bevel-socialcard -n SocialCard --style mesh`
- **Try it:** [Open in builder](/extensions/bevel-socialcards/builder/#v=1&s=eyJzdHlsZSI6Im1lc2gifQ)

### Blueprint

Blue paper with a fine grid. Rulers, dimension arrows and compass arcs sit in the margins only.

<Screenshot Src="/img/social-card-styles/blueprint.png" Alt="The blueprint style: a social card titled Build a fast static site with ASP.NET Core." Caption="The blueprint style, drawn by Bevel.SocialCards." />

- **Assets:** `background.png`, `background@2x.png` and `background.svg`.
- **Contrast:** Worst pixel: title 7.6:1, muted 5.3:1. Text is inset to 112px so it clears the arcs.
- **Preset:** `o.Style = SocialCardStyles.Blueprint;`
- **Editable copy:** `dotnet new bevel-socialcard -n SocialCard --style blueprint`
- **Try it:** [Open in builder](/extensions/bevel-socialcards/builder/#v=1&s=eyJzdHlsZSI6ImJsdWVwcmludCJ9)

### Geometric

Warm cream with bold flat shapes stacked on the left and right edges, a sawtooth along the bottom and a dotted rule on
top.

<Screenshot Src="/img/social-card-styles/geometric.png" Alt="The geometric style: a social card titled Build a fast static site with ASP.NET Core." Caption="The geometric style, drawn by Bevel.SocialCards." />

- **Assets:** `background.png`, `background@2x.png` and `background.svg`.
- **Contrast:** Worst pixel: title 16.5:1, muted 7.2:1. Text is inset to 112px.
- **Preset:** `o.Style = SocialCardStyles.Geometric;`
- **Editable copy:** `dotnet new bevel-socialcard -n SocialCard --style geometric`
- **Try it:** [Open in builder](/extensions/bevel-socialcards/builder/#v=1&s=eyJzdHlsZSI6Imdlb21ldHJpYyJ9)

### Bevel

The Bevel brand: Paper background, the Citrine gem cropped at the edges and a hazard stripe along the bottom.

<Screenshot Src="/img/social-card-styles/bevel.png" Alt="The bevel style: a social card titled Build a fast static site with ASP.NET Core." Caption="The bevel style, drawn by Bevel.SocialCards." />

- **Assets:** `background.png`, `background@2x.png` and `background.svg`.
- **Contrast:** Worst pixel: title 16.7:1, muted 6.2:1. Text is inset to 112px.
- **Preset:** `o.Style = SocialCardStyles.Bevel;`
- **Editable copy:** `dotnet new bevel-socialcard -n SocialCard --style bevel`
- **Try it:** [Open in builder](/extensions/bevel-socialcards/builder/#v=1&s=eyJzdHlsZSI6ImJldmVsIn0)

## Design your own background

```csharp title="Program.cs" nocompile
builder.Services.AddBevelSocialCards(o =>
{
    o.Background = "cards/background.png";
});
```

A background is one image behind the card text. Make it 1200 by 630 pixels, keep the middle quiet, and register it with
`o.Background`. Ready-made looks are in [Styles](#styles); this section is for drawing your own.

::: steps

### Start with the right canvas

Make a 1200-by-630-pixel artboard in Figma, Inkscape, Affinity, or any tool that exports PNG. Cards render at 1× scale,
so export a 1× PNG for the card. A 2× export (2400 by 1260) is handy for editing and high-density previews, but the card
does not need it.

### Lay the safe area over it

Download the overlay: [PNG](/img/social-card-safe-area/social-card-safe-area.png)
or [SVG](/img/social-card-safe-area/social-card-safe-area.svg). Put it on top of your artboard while you draw, then hide
it before exporting.

<Screenshot Src="/img/social-card-safe-area/social-card-safe-area.png" Alt="A 1200 by 630 diagram with labeled rectangles for the title, description and footer zones and 48 pixel logo slots." Caption="The safe-area overlay. Keep art out of the labeled zones." />

### Keep the text area calm

Draw detail in the margins and corners, not behind the text.

| Zone        | Rectangle                                        | What sits there                 |
|-------------|--------------------------------------------------|---------------------------------|
| Padding     | 72px on every side                               | Text never enters it. Art may.  |
| Title       | x72 to 1128, y96 to 390                          | Up to 3 lines of title.         |
| Description | x72 to 1128, y400 to 500                         | Up to 2 lines.                  |
| Footer      | x72 to 1128, y530 to 576                         | Site name, date, tag chips.     |
| Logo slots  | 48 by 48 at the top corners or bottom-inline-end | Keep clear when you use a logo. |

Treat x72 to 1128 and y96 to 576 as one text band. Keep text and logos outside the outer 24px too, because some platforms crop or
round the corners.

### Check the contrast

Text must stay readable on the **worst** pixel behind it, not the average. Aim for the title at 4.5:1 or more and the
muted text (description, footer) at 3:1 or more.

To check: pick the lightest and darkest color inside the text band with an eyedropper (or your browser devtools color
picker, which shows a contrast ratio) and compare each with your `--card-text` and `--card-muted` colors. Busy art makes
this hard, which is a good reason to keep the band flat.

### Export small

- Color space sRGB. Remove the ICC profile and metadata.
- PNG-24, under 200 KB. Run it through `oxipng -o 4 --strip all` if it is bigger.
- SVG under 100 KB, if you keep one as the editable source.
- A blur or heavy gradient does not survive SVG export. Ship those as PNG only.

### Plug it in

Put the file under `wwwroot` and point at it. A background set from a card's own data (front matter) is read from
`wwwroot` only; a path set in `o.Background` may also live under the content root:

```csharp title="Program.cs" nocompile
builder.Services.AddBevelSocialCards(o =>
{
    o.Background = "cards/background.png";
});
```

An explicit `Background` always wins over a style or stylesheet, so this is the reliable choice. To preview a background
on a card first, choose it under Background in the <xref:extensions/bevel-socialcards/builder>. The image stays in
your browser.

If you would rather keep it in CSS, set a variable in a stylesheet instead:

```css title="wwwroot/cards/style.css"
:root {
    --card-bg-image: url("/_card/assets/cards/background.png");
}
```

Register the stylesheet. The URL in it must start with `/_card/assets/`, followed by the path under `wwwroot`. The card
is a standalone page, so a plain `/cards/background.png` would not be found.

```csharp title="Program.cs" nocompile
builder.Services.AddBevelSocialCards(o =>
{
    o.Stylesheets.Add("cards/style.css");
});
```

:::

### No image at all

A background does not need a file. A gradient in CSS is smaller and always sharp:

```css title="wwwroot/cards/style.css"
:root {
    --card-bg: #4c1d95;
    --card-bg-image: linear-gradient(
        135deg, #312e81 0%, #be185d 100%);
    --card-text: #ffffff;
    --card-muted: #f3e8ff;
}
```

Keep `--card-bg` as a solid fallback color. Check the contrast at both ends of the gradient.

### Keep text away from edge art

If your art sits at the left and right edges, push the text inwards with `--card-padding-inline`. The default is 72px
and you must not go below it.

```css title="wwwroot/cards/style.css"
:root {
    --card-padding-inline: 112px;
}
```

The `blueprint`, `geometric`, and `bevel` styles use 112px for this reason.

### Edit the SVG source

Open the SVG in any editor that handles SVG, such as Inkscape (free), Figma or Boxy SVG, change shapes and colors, then
export a 1× PNG again. Keep shapes as vectors and put no text in the background: the card draws the text, and an image
would not follow your fonts or languages.

## Related

- <xref:extensions/bevel-socialcards/setup>
- <xref:extensions/bevel-socialcards/usage>
- <xref:extensions/bevel-socialcards/builder>
- <xref:extensions/bevel-socialcards/reference>
- [Open Graph image size and testing guide](/blog/open-graph-image-size-and-testing-guide/)

