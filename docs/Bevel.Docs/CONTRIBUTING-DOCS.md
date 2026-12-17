# Write docs for Bevel

You write the Bevel docs in Markdown. This guide shows you how. Read it once, then keep it open as a cheat sheet.

## TL;DR

Every page is one `.md` file under `docs/Bevel.Docs/Data/Docs/`. Start from this:

````markdown
---
title: Host under a sub-path
description: Serve your Bevel site from /docs instead of the domain root.
order: 3
---

Serve your site from `/docs` by setting the path base before you map pages.

```csharp title="Program.cs"
app.UsePathBase("/docs");
```

::: steps
### Set the path base
You call `UsePathBase` before `MapStatic`.
:::
````

Preview it with `dotnet watch --project docs/Bevel.Docs`.

Optional front matter: `layout: wide` drops the "On this page" rail and lets the article fill the space beside the sidebar. Use it only for interactive pages.

Optional front matter: `layout: tool` is `wide` plus a full-width page: the sidebar stays in the slide-over drawer at every width (the menu button is always shown) and the content grows to about 1800px. Use it only for a full-screen tool such as the social card builder. Put the tool right under the title and lead paragraph, and the longer explanation below it.

Text that must appear on more than one page lives once in `docs/Bevel.Docs/Snippets/*.md` inside a `<!-- #region name -->` block. Include it with `<<< @/docs/Bevel.Docs/Snippets/file.md#name render` (see Snippet include).

## Voice rules

Bevel's tone is plain and direct. You talk to the reader. You tell them what to do.

1. **Use second person.** Say "you" and "your". Never say "the user".
2. **Keep sentences short.** One idea each.
3. **Use plain words.** Explain jargon the first time, or skip it.
4. **Name the task.** Titles say what the reader wants to do, not how Bevel works inside.
5. **Show the snippet early.** After the lead, put the shortest working code, then explain it.
6. **Do not compare Bevel to other tools.** Describe what Bevel does. Stop there.
7. **Show, don't describe.** See below.
8. **Lead with purpose.** The first thing under the front matter is a sentence or two that says what the page is for and what the reader gets. Never open a page with a bare code block. Then show the snippet.
9. **Title every shell block.** Give each `bash` block `title="Terminal"`. Titles on other blocks name the file (`Program.cs`). A block with no title renders a slim bar with only the language and Copy, so leave the title off only for output or a tree.
10. **Never stack headings.** Every heading is followed by at least one sentence before the next heading or `::: steps` block. Use it to say what the subsections cover or how to choose between them. A heading that runs straight into another heading, or into the first step, fails the build (DOCS036). Tab labels are not headings, so `::: tabs` is fine.

    Before:

    ```markdown
    ## Troubleshooting
    ### The toolbar does not show
    ```

    After:

    ```markdown
    ## Troubleshooting
    Most problems come from the toolbar not loading. Start with the first fix, then work down.
    ### The toolbar does not show
    ```

### Show, don't describe

When prose tells the reader to write, register, configure or put something somewhere, show it as a complete, titled code block they can paste (whole file or whole method with its context). Keep the prose to the why. Inline code is for naming things, not for assembling code in a sentence.

Prefer including real compiled source (`<<< @/path/File.razor title="..."`) over retyping it, so the docs cannot drift. Wrap lines at 68 columns.

Before (prose assembles the code):

> `IncludeBaseStyles => false` drops the package CSS, so hero.css is the whole design. Register it as a plain stylesheet (`o.Stylesheets.Add("cards/hero.css")`) and reset the page in it: `html, body { margin: 0; padding: 0; overflow: hidden }`.

After (one sentence of why, then files):

````markdown
The template drops the package CSS, so its stylesheet is the whole
design. It resets the page itself.

<<< @/eng/SocialCardExamples/Templates/HeroCard.razor title="Components/HeroCard.razor"

<<< @/eng/SocialCardExamples/wwwroot/cards/hero.css title="wwwroot/cards/hero.css"

```csharp title="Program.cs" nocompile
builder.Services.AddBevelSocialCards(o =>
{
    o.Stylesheets.Add("cards/hero.css");
});
```
````

Use American English spelling: color, behavior, license (noun and verb), catalog, center, gray, -ize (customize, normalize). `AmericanSpellingTests` fails the build on common British spellings. Add `<!-- spelling: allow -->` to a line that must keep one, for example a quoted license text. Fenced code blocks are skipped.

Also: use active voice. Explain "why" only when behavior would otherwise surprise the reader. Keep task pages focused on the happy path; put threat models, internal storage mechanics and exhaustive host-by-host edge cases in `reference/` (such as `reference/internals` and `reference/security`).

| Don't | Do |
| --- | --- |
| The user adds a dataset by declaring a record. | You add a dataset by declaring a record. |
| A dataset is added with `[DataSource]`. | You add a dataset with `[DataSource]`. |
| Utilize the aforementioned attribute to facilitate loading. | Add the attribute. Bevel loads the files. |
| Understanding the prebuild pipeline. | How your data becomes typed C#. |
| Configuration of PathBase. | Host under a sub-path. |
| It is like other generators, but faster. | Bevel renders every page at build time. |
| Bevel's `BevelPrebuild` target orchestrates dataset materialization. | Bevel reads your files during `dotnet build`. |

## Page skeleton

Every task page follows the same order.

1. **Front matter.** Title, description, order.
2. **Lead and TL;DR snippet.** One or two sentences on what the page is for, then the shortest working code.
3. **Steps.** What you do, in order. Use `::: steps` when the order matters.
4. **Optional note.** Add a `> [!NOTE]` or `> [!TIP]` only when a behavior would otherwise surprise the reader. Skip generic "why it works this way" boxes that restate the page or explain internals.
5. **Related links.** Use cross-references, not raw URLs.

````markdown
---
title: Add a dataset
description: Declare a record, point it at a folder, and read it from your pages.
order: 1
---

Load files into typed C# data by putting `[DataSource]` on a record.

```csharp
[DataSource("Posts", "./*.md")]
public record Post(string Title);
```

::: steps
### Declare the record
You write a C# record for one item.

### Read it in a page
You inject `ISiteData` and read `Posts`.
:::

## Related

- <xref:BevelOptions.PathBase>
````

## Front matter reference

Front matter is YAML between two `---` lines at the top of the file.

| Field | Required | What it does |
| --- | --- | --- |
| `title` | Yes | Page heading, browser title, sidebar label. |
| `description` | Yes | One sentence for search results and link previews. **160 characters or fewer.** Longer fails or warns at build. |
| `order` | Yes | Number that sorts the page inside its section. Lower comes first. |
| `nav` | No | Set `nav: false` to keep a page published but hide it from the sidebar, prev/next links, section landing lists and site search. Use it for "moved" stubs so old links keep working. Default `true`. |
| `since` | No | Bevel version that added the feature, such as `0.5`. Shows a badge. |
| `seoTitle` | No | Title for the browser tab, search results, `og:title` and `twitter:title`. Falls back to `title`. Bevel adds ` — Bevel docs` unless the text already contains "Bevel". The H1, sidebar, breadcrumbs and prev/next links keep `title`. |
| `ogImage` | No | Path to a hand-made social card image. When set, Bevel does not generate a card for the page. Leave it out to get a generated card. |
| `label` | No | Short pill (16 characters or fewer) shown after the title in the sidebar and in the badge row under the page heading. Breadcrumbs and prev/next keep plain `title`, so do not repeat the label in the title. |
| `labelTone` | No | Color of the pill: `neutral` (default), `accent`, `new`, `caution` or `ink` (inverted: the text color as the fill, so it flips with the theme). Any other value fails the build (DOCS034); a label over 16 characters fails too (DOCS035). Example: `label: Tutorial` with `labelTone: accent`. |
| `sponsor` | No | Picks the sponsor card message by id from `Data/Sponsor/sponsor.yml`. `none` or `false` hides the card. Default: the message that matches the page URL. |
| `card` | No | Tweaks the generated social card, for example `card:` with `title`, `description`, `tags` or `template: hero` (the big gem layout). Ignored when `ogImage` is set. |

**Labeling policy.** Use labels sparingly: a page with a label should stand out for a reason. The vocabulary is `Tutorial` (accent), `Preview` (accent, the API may change before 1.0), `Tool` (neutral, an interactive full-screen tool) and `Advanced` (ink, the deep end of a section). `New` (tone `new`) is only for pages added in the current release. Remove it at the next release.

You do not set `slug` or `section`. Bevel takes the slug from the file name and the section from the folder.

## Sponsor card messages

The card under "On this page" reads `Data/Sponsor/sponsor.yml`. Each item has an `id` (required, unique), `title` (about 6 words), `body` (one or two short sentences, about 140 characters or fewer), and optional `match`, `cta` (default "Sponsor Bevel") and `url` (default GitHub Sponsors). Write in the second person, plainly, with no pressure.

`match` lists URL prefixes such as `/deploy/`. The longest prefix of the page URL wins, so `/extensions/bevel-socialcards/` beats `/extensions/`. The one item without `match` is the default. To pick a message by hand, set `sponsor: {id}` in the front matter. Use `sponsor: none` to hide the card. Pages with `layout: wide` or `layout: tool` have no rail and no card.

## Sections and ordering

The docs have nine sections. Each is a folder under `Data/Docs/`:

```tree
Data/Docs/
├── get-started/
│   ├── _index.md      # section landing, order: 1
│   └── install.md     # order: 1
├── content/
├── pages/
├── deploy/
├── extensions/
├── recipes/
├── reference/
├── help/
└── community/
```

- Every folder has an `_index.md`. It is the section landing page at `/{section}/`.
- The `order` in `_index.md` sorts the section in the sidebar.
- The `order` in other files sorts pages inside the section. Ties sort by title.
- Previous and next links run in this order across all sections.
- Leave gaps (`10`, `20`, `30`) if you expect to insert pages later.

## Extension cheat sheet

> [!IMPORTANT]
> Syntax may be refined during Phase 3. Check the Markdown tests in `tests/Bevel.Docs.Tests` for the final form.

An unknown alert kind, container name, or component fails the build. That is on purpose.

### One extension = one group

Each optional package gets exactly one entry under `extensions/`. Social cards, Markdown and every future package follow the same rule, so the Extensions page stays a short list instead of a sprawl.

- A package `Bevel.Foo` maps to the slug `bevel-foo`.
- A package with more than one page is a folder, `extensions/bevel-foo/`, with an `_index.md` (overview, install, a quick start of about five lines, and a `::: cards` grid to the subpages). Model it on `extensions/bevel-markdown/` or `extensions/bevel-socialcards/`.
- The group's `_index.md` title is the package name, for example `Bevel.SocialCards`. Subpage titles are short and never repeat the package or feature name: "Set it up", "Use it", "Design", "Reference".
- Aim for six subpages or fewer. Merge into a longer page with H2 sections before you add a page. The usual shape is Set it up, Use it, Design (or Components), Reference, plus a tool page if you have one.
- Every guide, reference page, recipe, gallery and tool for the package is a subpage in that folder, or a section inside one. Keep URLs short (`/extensions/bevel-foo/usage/`).
- A small package may stay a single file, `extensions/bevel-foo.md`, until it needs subpages. Then turn it into a folder.
- `extensions/_index.md` has exactly one card per package.
- Other sections, such as Recipes, may link into the group (one card or an `<xref:>`) but never host extension pages. No page outside `extensions/` has a slug that starts with a package slug.
- The rule is enforced by `ExtensionsStructureTests` in `tests/Bevel.Docs.Tests`.

### Alerts

Six kinds: `NOTE`, `TIP`, `IMPORTANT`, `WARNING`, `CAUTION`, `TRY`. `TRY` is the "Try it" action callout: a short instruction the reader should do right now. Any other kind fails the build (DOCS010).

```markdown
> [!TIP]
> Run `dotnet watch` to see edits as you type.
```

### Steps

Each `###` heading becomes one numbered step. Step headings keep their anchor but stay out of the "On this page" rail. The container must start with a `###` heading (DOCS011). Always write `###`: when no `##` heading comes before the container, the steps sit directly under the page title and their titles render as `h2`, so the heading outline never skips a level.

````markdown
::: steps
### Install the template
You run `dotnet new install Bevel.Templates`.

### Create a site
You run `dotnet new bevel`.
:::
````

### Cards

One list. Each item is `[Title](link) — description`. Add an icon (a Material Symbols name) with `{icon=name}` right after the link. The default icon is `article`. A name that is not in the icon font fails the build (DOCS012) with the file, line and the nearest names. Anything else malformed fails too.

```markdown
::: cards
- [Datasets](/content/datasets/){icon=database} — Load files into typed C#.
- [Export](/deploy/exporting/) — Write static HTML.
:::
```

### Showcase

A short row of linked screenshots, used on the home page ("See what people build"). One list. Each item is `[Title](link){img=name} — description`. `{img=name}` names a pair of 800x500 images, `wwwroot/img/samples/name-light.png` and `name-dark.png`. The images lazy-load, carry width and height, and switch with the theme. It is a quiet-tier surface (see DESIGN.md, "Surface tiers"). A malformed item fails the build (DOCS012). Use it on the home page only.

```markdown
::: showcase
- [Bevel Dispatch](/recipes/blog/){img=blog-home-thumb} — A blog with Markdown posts and tags.
:::
```

### Adding an icon

The icon font is a subset, so a name only works if it is in the manifest. To add one: (1) find the name on https://fonts.google.com/icons (Rounded style); (2) add it to `docs/Bevel.Docs/wwwroot/fonts/material-symbols.icons.txt`; (3) run `eng/fetch-icons.sh`, which sorts the manifest, fetches the subset from the Google Fonts API and rewrites `wwwroot/fonts/material-symbols-rounded.woff2`. It also stamps the font's content hash (`?v=…`) onto the font URL in `wwwroot/css/site.css` and the preload in `Components/App.razor`, so browsers never keep an old subset (a missing icon renders as its name, such as "favorite" showing as "F"). Commit the manifest, the font and those two files. Reuse existing names for the same concept (for example `publish` for deploying, `bolt` for quickstart, `account_tree` for how it works). `IconManifestTests` fails if Razor, C#, JS or Markdown uses an icon that is not in the manifest.

### Tabs

Each `### Label` heading or `== Label` line starts a tab. The first tab shows by default. A tab can hold any Markdown, including code blocks. Content before the first label fails the build (DOCS013).

````markdown
::: tabs
### macOS
You run `brew install dotnet`.

== Windows

```bash
winget install Microsoft.DotNet.SDK.10
```
:::
````

An unknown `::: name` container fails the build (DOCS014). Known containers: `steps`, `cards`, `tabs`.

### Snippet include

Pull code from a repo file. `@` is the repo root. Put the line on its own. Options after it work like code block options. The file and region must exist, and the path must stay inside the repo, or the build fails (DOCS025 syntax or path, DOCS026 missing file, DOCS027 missing region).

```markdown
<<< @/samples/Bevel.Conference/Program.cs#pathbase {2-3} showLineNumbers
```

The language comes from the file extension and the title defaults to the file path (override with `title="..."`). Without `#region`, you get the whole file. Mark code in the source file. Inner region markers are removed and the code is dedented.

| File type | Markers |
| --- | --- |
| C# | `#region name` / `#endregion name` |
| Razor | `@* #region name *@` / `@* #endregion name *@` |
| XML, csproj | `<!-- #region name -->` / `<!-- #endregion name -->` |
| YAML, shell | `# #region name` / `# #endregion name` |

#### Render a Markdown file instead of showing it

Add `render` to include a Markdown file as page content, not as a code block. The help/changelog page does this with the real changelog:

```markdown
<<< @/CHANGELOG.md render
```

- The first H1 is dropped, so the page keeps its own title. Any other H1 becomes an H2. H2 and below keep their level, so write the intro above the include and keep the file's headings at H2 or lower.
- Relative links become GitHub `blob/main` URLs, and relative images become `raw.githubusercontent.com` URLs. Root-relative (`/content/`), `#anchor`, `xref:` and absolute links stay as written.
- A region (`#name`) works too. No other options are allowed (DOCS025).
- The file is a build input, so editing it reruns the docs prebuild.
- Only extensions that run after the include (code blocks, xrefs) process the included blocks. Do not use tabs, cards, steps or badges in a file you render this way.

### Code block options

Put options after the language on the opening fence.

````markdown
```csharp title="Program.cs" {3-5} showLineNumbers
var builder = WebApplication.CreateBuilder(args);
builder.Services.AddBevel();
builder.Services.AddRazorComponents();
var app = builder.Build();
app.MapStatic("/", Home);
```
````

| Option | Effect |
| --- | --- |
| `title="Program.cs"` | Shows a file name above the code. |
| `{3-5}` | Highlights lines 3 to 5. |
| `showLineNumbers` | Shows line numbers. |
| `nocompile` | Has no visual effect. `DocsSnippetTests` compiles every inline `csharp` block against Bevel; add this to a fragment that cannot compile, such as a lone attribute line. Use it sparingly. |
| `diff` | Marks `+ ` lines as added and `- ` lines as removed. Unchanged lines start with two spaces. The markers are removed from the output. A line with no marker fails the build (DOCS021). Keep the real language, such as `csharp diff`. |

A bad range (`{0}`, `{5-3}`, past the last line) fails the build (DOCS020). Write `tree` blocks the normal way; they use a different renderer.

### Components

Only these components are allowed. Put each on its own line, outside code fences, with double-quoted parameters. A tag inside a paragraph or a code fence stays plain text.

| Component | Parameters | Use it for |
| --- | --- | --- |
| `<Since Version="0.2" />` | `Version` (required) | A "since version" badge. |
| `<DiagnosticTable />` | none | The list of diagnostic codes, each linked to its page. |
| `<OptionsTable For="BevelOptions" />` | `For`: `BevelOptions` or `MSBuild` (required) | The options or MSBuild properties table. |
| `<Screenshot Src="/img/a.png" Alt="..." Caption="..." Dark="/img/a-dark.png" />` | `Src`, `Alt` (required); `Caption`, `Dark`, `Priority` | A screenshot with an optional dark-mode image. Rendered through `Bevel.Images` (see below). Set `Priority="true"` on an image above the fold so it loads eagerly with a high fetch priority; it is ignored when `Dark` is set. |
| `<TemplatePicker />` | none | A `dotnet new` command builder with a copy button. |
| `<SocialCardBuilder />` | none | The social card builder (`wwwroot/js/social-card-builder.js`). Only on `extensions/bevel-socialcards/builder`. |

Any other tag, an unknown parameter, a missing required parameter or a bad value fails the build (BEVELMD003, BEVELMD004, BEVELMD005) with the file and line. An unknown tag lists the allowed names. Syntax problems fail while the pages are prebuilt; unknown names and parameters fail when the page is rendered or exported. To add a component, create the Razor file in `Components/Docs/` with `@attribute [MarkdownComponent]` (the Bevel.Markdown registry discovers it in this assembly); use `[Parameter, EditorRequired]` for required parameters and an enum for a fixed set of values.

#### Screenshots are optimized at export

`<Screenshot>`, the `::: showcase` container and the social-card builder preview render their PNGs with Bevel.Images (registered in `Program.cs`: widths 480, 800, 1280 and 1920, quality 85, `sizes` for the 640 px article column). Each emits a `<picture>` with WebP variants, the PNG as the fallback `<img>` and intrinsic `width`/`height`.

- **Light and dark.** A pair is one `<BevelImage DarkSrc Theme="Attribute">` (or, from Markdown extensions, `BevelImageMarkers.Img(...)` with `data-bevel-theme="attribute"`). It renders two sibling `<picture data-bevel-theme="light|dark">`. CSS (`docs-components.css`, `site.css`) shows the one that matches `:root[data-theme]`, or `prefers-color-scheme` when the visitor has not chosen. The hidden one is `display:none` with `loading="lazy"`, so the browser never fetches it.
- **Markers are rewritten at render time.** Markdown is rendered statically, so extensions emit an `<img data-bevel-image>` marker and `PageBody` (and the home page) pass the HTML through `<BevelHtml>`.
- **Commit the PNG only.** Put it under `wwwroot/img/`, about 2560 px wide for a 1280 px capture at 2x. Never commit `.webp` files: variants are encoded into `obj/bevel-images` and written only to the export (`artifacts/docs-site`). In Development a middleware serves them, so nothing lands in the source tree.
- **Strip PNG text chunks** (`tEXt`, `iTXt`, `tIME`, for example ImageMagick's `date:create`). Bevel.Images cannot encode a PNG that carries them, serves it as-is and logs BEVEL133. Save with `magick in.png -strip out.png`.
- **Keep it under 40 megapixels** (the `MaxSourcePixels` default), or it is served unoptimized.
- A hand-written raster `<img>` in Razor is not optimized. Use `<Screenshot>` or `<BevelImage>` for any raster over a few KB. SVG and small logos stay plain `<img>`.

The data behind the tables lives in `Data/Diagnostics/diagnostics.yml` (one entry per `BEVELnnn` code; each code also gets a page at `/reference/diagnostics/bevelnnn/`) and `Data/Options/*.yml`. Edit the YAML, not the pages.

### Cross-references

Link by name instead of by URL, so links survive moves. A link that does not resolve fails the build (DOCS033) and lists the nearest names.

| Write | Links to |
| --- | --- |
| `[[BEVEL012]]` | The diagnostic page, with the code as the text. |
| `<xref:BevelOptions.PathBase>` | The option on the options page. MSBuild properties use `MSBuild.BevelPrebuildEnabled`. |
| `[the quickstart](xref:get-started/quickstart)` | A page by its uid. The default uid is the URL path (`section/slug`). Add `uid: my.name` to the front matter for a custom one. |
| `[install](xref:get-started/quickstart#create-the-site)` | A heading on a page: `uid#heading-id`. |

## Preview and build

Preview while you write. In Rider or Visual Studio, pick the **Docs (live preview)** launch profile and press F5. From a terminal:

```bash
dotnet watch --project docs/Bevel.Docs
```

The site opens at `http://localhost:5280/`. It runs in Development, so pages render live at the root (no `/bevel` prefix) and saved edits show up when you reload. Search says it is only available on the published site. That is expected: the search index is built from the exported files.

Build the full static site, the same way CI does:

```bash
./eng/docs-build.sh
```

It builds in Release, exports to `artifacts/docs-site` with the `/bevel` path base, indexes the pages with Pagefind (the `Bevel.Pagefind` export step), and checks every internal link. To browse the result with working search, serve the export under `/bevel/`:

```bash
mkdir -p /tmp/docs-preview && ln -sfn "$PWD/artifacts/docs-site" /tmp/docs-preview/bevel
python3 -m http.server 8000 --directory /tmp/docs-preview
```

Then open `http://localhost:8000/bevel/`.

Fix every build error and warning before you open a pull request. Bad cross-references, missing snippet regions, unknown components, and long descriptions all show up here.

## Before you submit

- [ ] Front matter has `title`, `description` (160 characters or fewer), and `order`.
- [ ] A TL;DR snippet comes first.
- [ ] You wrote in second person, with short sentences.
- [ ] No comparisons to other tools.
- [ ] Links use `[[CODE]]` or `<xref:...>`.
- [ ] The build passes with no warnings.
- [ ] A new package has one `extensions/bevel-*` entry and one card (see "One extension = one group").

## Social cards (link preview images)

Every page gets a 1200×630 Open Graph image, generated at export time by `Bevel.SocialCards`. Home uses the gem "hero" card, section index pages share `cards/docs.png`, and every other page gets its own card from its `title` and `description`.

- **Default:** write nothing. The card uses `title`, `description` and the section name.
- **Tweak a card:** add `card:` front matter. Example: `card:` then `  template: hero` for a standout page, or `  title:` to shorten a long title.
- **Use your own image:** set `ogImage`. The page is skipped by the generator and links to your PNG.
- **Preview:** run `dotnet watch --project docs/Bevel.Docs`, then open `/cards/{section}-{page}.png`. The URL is the page URL with slashes turned into dashes, so `/get-started/quickstart/` is `/cards/get-started-quickstart.png`. `/cards/home.png` and `/cards/docs.png` are the shared cards.
- **Fonts:** cards use Inter (bundled) and JetBrains Mono. Characters outside Latin log a `BEVEL104` warning. Fix them with a font in `Program.cs`.
- **Hero template CSS:** `wwwroot/cards/hero.css` styles `Components/HeroCard.razor`. The card engine ignores `repeating-linear-gradient` (it drops the whole sheet) and `overflow: hidden` on `html` or `body`; keep to flat fills.
