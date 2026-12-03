# Your social card

`Components/SocialCard.razor` is an editable copy of the built-in `DefaultSocialCard`; `wwwroot/cards/social-card.css` is its stylesheet.
You chose the **BEVEL_STYLE_NAME** style (`dotnet new bevel-socialcard --style <name>`): `wwwroot/cards/style.css` is your editable copy of it.

## Register

```csharp
builder.Services.AddBevelSocialCards(o =>
{
    o.UseTemplate<SocialCard>();                    // YOUR copy (add `@using` for your Components namespace)
    o.Stylesheets.Add("cards/social-card.css");     // relative to wwwroot
    o.Stylesheets.Add("cards/style.css");           // your editable copy of the BEVEL_STYLE_NAME style
    // Image styles (mesh, blueprint, geometric, bevel): style.css already points at cards/background.png.
});
```

## Package preset or your own copy?

- **Use the package preset** (`o.Style = SocialCardStyles.Bevel;`): nothing to maintain and it improves with Bevel updates, but you cannot edit it.
  Delete `cards/style.css` and `cards/background.*` if you go this way.
- **Own an editable copy** (this folder): change colors, fonts or the background freely; you keep it across upgrades.

Files in `wwwroot/cards/`:

- `style.css`: the style's CSS variables (`--card-text`, `--card-accent`, `--card-padding-inline`...). Image styles set `--card-bg-image` to `cards/background.png`.
- `background.png` (1200×630, the one the card uses), `background@2x.png` (2400×1260 for editing) and `background.svg` (vector source, where the style has one; mesh is PNG only).
- `social-card-safe-area.svg` / `.png`: overlay showing where text sits. Keep busy art out of the text band and keep text/background contrast at 4.5:1 (title) and 3:1 (muted).


## Name it with `-n`

```bash
dotnet new bevel-socialcard -n SocialCard   # Components/SocialCard.razor
dotnet new bevel-socialcard -n HeroCard     # an extra template: o.AddTemplate<HeroCard>("hero")
```

Without `-n` the CLI names the file after the current folder, so always pass it.
Cards are then exposed with `app.MapSocialCards(...)` and `<SocialCardMeta />`.

## How it works

- `Card` (`SocialCardData`): title, description, date, tags, site name... already merged with your defaults.
- `Layout`: resolved `SocialCardLayout` (logo position, show footer/tags/date, max lines). `Dir`: `auto`/`ltr`/`rtl`.
- `Asset("cards/logo.svg")`: URL for a file under `wwwroot`; tracked and hashed so edits invalidate the cache.
- `FormatDate(date)`: invariant-culture date formatting.
- `@inherits SocialCardComponent<MyCardData>` gives a strongly typed `Card` (derive `MyCardData` from `SocialCardData`).
- Override `IncludeBaseStyles => false` for a fully custom design that skips the package stylesheet.

## Why plain CSS, not `.razor.css`

Scoped `.razor.css` is compiled into the app's `*.styles.css` bundle. A card is rendered as a standalone document
that never loads that bundle, so scoped styles would not apply. Use a plain stylesheet registered in `Stylesheets`.
