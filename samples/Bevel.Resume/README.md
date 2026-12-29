# Megan Liu — Resume & Hire-Me Sample

A personal resume, case-study portfolio, and contact hub built with Bevel. Styled as a Swiss Architectural Monograph (Cool Gallery Paper, International Cobalt, self-hosted `Space Grotesk` + `Inter` + `JetBrains Mono`), it lets you replace the YAML, Markdown, CSV, TOML, and JSONL files under `Data/` with your own history, then export plain HTML plus a downloadable vCard (`/contact.vcf`), JSON Resume (`/resume.json`), and a print-ready one-page CV (`/print`).

All names, employers, quotes, and contact details in this sample are fictional placeholders.

## Run and export

```sh
# Live in Development at http://localhost:5011 (includes the edit drawer and Dossier dev panel):
dotnet run --launch-profile "Resume (run)"

# Static export into wwwroot/ (minified HTML/CSS, social cards, vCard, JSON Resume, sitemap):
dotnet run -c Release -- --bevel-build

# Deploy under a sub-path (such as GitHub Pages project sites):
BEVEL_PATH_BASE=/resume BEVEL_SITE_URL=https://example.github.io dotnet run -c Release -- --bevel-build
```

## Make this yours in 5 minutes

| What to change | File |
| --- | --- |
| Name, avatar, availability, email, services, education | `Data/Profile/profile.yaml` and `wwwroot/img/avatar.png` |
| Jobs and timeline highlights | `Data/Roles/*.md` |
| Case studies and outcomes | `Data/Projects/*.md` |
| Skill matrix and categories | `Data/Skills/skills.csv` |
| Colleague endorsements | `Data/Endorsements/endorsements.toml` |
| Conference talks | `Data/Talks/talks.jsonl` |
| Theme tokens and print styles | `Styles/site.css` |

## Routes

`/`, `/work`, `/work/{slug}`, `/skills/{slug}`, `/print`, `/404.html`, `/contact.vcf`, `/resume.json`, `/sitemap.xml`, `/robots.txt`, `/cards/home.png`, `/cards/work/{slug}.png`.

## Bevel features used

| Feature | Where |
| --- | --- |
| Multi-format `[DataSource]` | YAML (`profile.yaml`), Markdown (`Roles`, `Projects`), CSV (`skills.csv`), TOML (`endorsements.toml`), JSONL (`talks.jsonl`) |
| `[Unique]`, `[Reference]` | Unique slugs; optional `CaseStudy.Role` resolved from `Roles` |
| Grouping | `[GroupBy("Skills")]`, `[GroupBy("Categories")]`, `[GroupByDate("Timeline")]`, `[GroupByFlag("Featured")]` |
| Build-time validation & loader | `ValidateRole` processor, `ResumeMetricsLoader` (`IBevelDataLoader<ResumeMetrics>`) |
| Markdown & components | `ExcerptProcessor`, `WordCountProcessor`, `ReadingMinutesProcessor`, `<TableOfContents>`, `<OutcomeBanner />` (`[MarkdownComponent]`) |
| Non-HTML static endpoints | `/contact.vcf` (`VCardBuilder`) and `/resume.json` (`JsonResumeBuilder`) |
| `Bevel.Images` | `<BevelImage>` responsive WebP variants for `wwwroot/img/avatar.png` |
| Social cards | `SocialCardStyles.MinimalLight` + `wwwroot/cards/card.css` (`Space Grotesk` + per-card photo) |
| Structured data | `ProfilePageNode`, `PersonNode`, `ArticleNode`, `BreadcrumbNode` |
| Minify & Editor | `MapMinifiedAssets("Styles", "/css", "**/*.css")` and `<Editable>` regions |
| Dev tools | `ResumeDevToolsPanel` (`resume.dossier`) at `/_bevel` in Development |
