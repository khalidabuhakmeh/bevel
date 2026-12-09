---
title: 2. Speakers from YAML
seoTitle: "Load YAML data in a .NET static site with Bevel"
description: Declare a Speakers dataset from one YAML file and list the speakers on the home page.
order: 2
since: "0.1"
---

A conference needs people. Five speakers fit in one YAML file, so you load them as one dataset.

<<< @/samples/Bevel.Conference/Data/Speakers/Speaker.cs title="Data/Speakers/Speaker.cs"

::: steps
### Describe a speaker
Create `Data/Speakers/Speaker.cs` with the file at the top of this page. Three things happen here:

- `[DataSource("Speakers", "./speakers.yaml")]` names the dataset and its file.
- `OrderBy = "Name"` sorts the list.
- `[Unique(IgnoreCase = true)]` on `Id` fails the build if two speakers share an id. You will use that id for URLs and references.
- `Photo` is optional. It is `null` unless a speaker's YAML has a `photo:` path under `wwwroot`. The avatar below falls back to a monogram, so you can add photos later.

### Write the people
Create `Data/Speakers/speakers.yaml`. A YAML list becomes a list of records. Keys match the record's members, ignoring case:

<<< @/samples/Bevel.Conference/Data/Speakers/speakers.yaml#speakers-yaml title="Data/Speakers/speakers.yaml"

### Add an avatar
Each speaker gets a small avatar: their photo when `Photo` is set, and a colored monogram tile otherwise. Copy [`Components/SpeakerAvatar.razor`](https://github.com/khalidabuhakmeh/bevel/blob/main/samples/Bevel.Conference/Components/SpeakerAvatar.razor) from the sample into your `Components/` folder, as you did with the stylesheet. It is plain Razor and SVG, so you do not need to read it. You use it as `<SpeakerAvatar Speaker="speaker" Size="40"/>`.

> [!TIP]
> The avatars here are tiles, not photos. When you add real photos, Bevel.Images can resize and optimize them at build time. It is optional and this tutorial does not need it. See <xref:extensions/bevel-images>.

### List them on the home page
Add the speakers list under the banner. `Pages/HomePage.razor` now reads:

```razor title="Pages/HomePage.razor"
@layout MainLayout
@inject ISiteData Data
@inject ISiteLinks Links

<SectionContent SectionName="head">
  <title>@Data.Site.Title</title>
</SectionContent>

<section class="hero">
  <p class="eyebrow">May 12–13, 2027 · @Data.Site.City</p>
  <h1>@Data.Site.Title</h1>
  <p class="lead">@Data.Site.Tagline</p>
</section>

<figure class="photo banner">
  <img src="@Links.Asset("/img/atmosphere.jpg")"
       width="2000" height="900" fetchpriority="high"
       decoding="async"
       alt="Silhouetted heads of an audience in a darkened hall,
            facing a large lit screen with a speaker on it."/>
</figure>

<h2>Speakers</h2>
<ul class="speakers">
  @foreach (var speaker in Data.Speakers)
  {
    <li>
      <SpeakerAvatar Speaker="speaker" Size="40"/>
      <strong>@speaker.Name</strong>
      <span>@speaker.Role</span>
    </li>
  }
</ul>
```
:::

## Run the site

If `dotnet watch` is still running, save and refresh. If not, start it again with `dotnet watch --no-hot-reload`. You should see five speakers under the banner, each with a monogram avatar, sorted by name: Ada, Jonas, Mateo, Priya, Sam.

<Screenshot Src="/img/tutorial/speakers-light.png" Dark="/img/tutorial/speakers-dark.png" Alt="The home page with the hero and audience photo, then a Speakers heading above a ruled list of five speakers. Each row has a colored monogram tile, the name and the role: Ada Okafor, Jonas Lindqvist, Mateo Ribeiro, Priya Raman and Sam Carter." Caption="Step 2: five speakers with monogram avatars, loaded from speakers.yaml." />

> [!TRY]
> Add a sixth speaker to the YAML and save. A card appears. Now copy an `id` so two speakers share it. The build fails and the error points at the duplicate. Remove the copy.

> [!NOTE]
> **Why it works this way.** A dataset is a typed list, not a bag of text. You get `speaker.Name` with completion, and Bevel checks the data before your page ever runs.

Next: <xref:get-started/tutorial/sessions>.
