---
title: 2. Speakers from YAML
description: Declare a Speakers dataset from one YAML file and list the speakers on the home page.
order: 2
since: "0.1"
---

<<< @/samples/Bevel.Conference/Data/Speakers/Speaker.cs title="Data/Speakers/Speaker.cs"

A conference needs people. Five speakers fit in one YAML file, so you load them as one dataset.

::: steps
### Describe a speaker
Create `Data/Speakers/Speaker.cs` with the file above. Three things happen here:

- `[DataSource("Speakers", "./speakers.yaml")]` names the dataset and its file.
- `OrderBy = "Name"` sorts the list.
- `[Unique(IgnoreCase = true)]` on `Id` fails the build if two speakers share an id. You will use that id for URLs and references.

### Write the people
Create `Data/Speakers/speakers.yaml`. A YAML list becomes a list of records. Keys match the record's members, ignoring case:

<<< @/samples/Bevel.Conference/Data/Speakers/speakers.yaml#speakers-yaml title="Data/Speakers/speakers.yaml"

### List them on the home page
Add the speakers list under the hero section. `Pages/HomePage.razor` now reads:

```razor title="Pages/HomePage.razor"
@layout MainLayout
@inject ISiteData Data

<SectionContent SectionName="head">
  <title>@Data.Site.Title</title>
</SectionContent>

<section class="hero">
  <p class="eyebrow">May 12–13, 2027 · @Data.Site.City</p>
  <h1>@Data.Site.Title</h1>
  <p class="lead">@Data.Site.Tagline</p>
</section>

<h2>Speakers</h2>
<ul class="speakers">
  @foreach (var speaker in Data.Speakers)
  {
    <li>
      <strong>@speaker.Name</strong>
      <span>@speaker.Role</span>
    </li>
  }
</ul>
```
:::

## Run it

If `dotnet watch` is still running, save and refresh. If not, start it again with `dotnet watch`. You should see five speaker cards under the hero, sorted by name: Ada, Jonas, Mateo, Priya, Sam.

<Screenshot Src="/img/tutorial/speakers.png" Alt="The home page with a Speakers heading and five cards: Ada Okafor, Jonas Lindqvist, Mateo Ribeiro, Priya Raman and Sam Carter, each with a role." Caption="Step 2: five speakers, loaded from speakers.yaml." />

Try it: add a sixth speaker to the YAML and save. A card appears. Now copy an `id` so two speakers share it. The build fails and the error points at the duplicate. Remove the copy.

> [!NOTE]
> **Why it works this way.** A dataset is a typed list, not a bag of text. You get `speaker.Name` with completion, and Bevel checks the data before your page ever runs.

Next: <xref:get-started/tutorial/sessions>.
