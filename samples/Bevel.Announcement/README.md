# Bevel.Announcement

A lifestyle announcement and wedding sample (*Clara & Mateo · October 17, 2026*) styled as a sunlit botanical estate invitation.

## Run & export

```bash
dotnet run --project samples/Bevel.Announcement
ASPNETCORE_ENVIRONMENT=Production dotnet run --project samples/Bevel.Announcement -c Release -- --bevel-build
```

## Features used

- Multi-format `[DataSource]`: YAML (`wedding.yaml`), CSV (`schedule.csv`, `registry.csv`), TOML (`lodging.toml`), Markdown (`Story/*.md`), JSONL (`faq.jsonl`).
- Valid RFC 5545 weekend calendar export (`/wedding.ics`), `/schedule.json`, `[GroupBy("Days")]`, `IProcessor<StoryChapter>` (`ValidateStory`), `IBevelDataLoader<WeekendSummary>`, and `[MarkdownComponent]` (`<DetailCard />`).
- `Bevel.Images` WebP variants (`480w`, `800w`, `1280w`), `Bevel.SocialCards` (`MinimalLight`), `Bevel.StructuredData` (`Event`, `Place`, `PostalAddress`, `Article`, `Breadcrumb`), `Bevel.Minify`, `Bevel.Editor`, and custom DevTools panel.

## Photo credits (Wikimedia Commons)

- *Longwood Gardens conservatory in June 2022* by Afever (CC BY 4.0)
- *Vineyard in Caussiniojouls* by Christian Ferrer (CC BY 4.0)
- *Decorative flowers and fruits on the wedding table with blurry background* by Shixart1985 (CC BY 2.0)
- *Vibrant Vineyard in Autumn* by Tojiwiv87 (CC0)
