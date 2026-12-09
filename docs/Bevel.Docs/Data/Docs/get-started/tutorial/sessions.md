---
title: 3. Sessions in Markdown
seoTitle: "Markdown content with front matter in Bevel"
description: Write one Markdown file per session and link each to its speaker with a reference.
order: 3
since: "0.1"
---

A talk is a document, so it gets a Markdown file. The block below is one real session. The `speakerId` line connects it to a speaker from step 2.

<<< @/samples/Bevel.Conference/Data/Sessions/forty-seconds.md title="Data/Sessions/forty-seconds.md"

::: steps
### Describe a session
Create `Data/Sessions/Session.cs`:

<<< @/samples/Bevel.Conference/Data/Sessions/Session.cs title="Data/Sessions/Session.cs"

Here is what Bevel does with it:

- `"./**/*.md"` reads every Markdown file in this folder and below.
- Front matter keys fill the matching members. `start`, `minutes`, `room` and `summary` are plain values.
- `Slug` comes from the file name. `RawMarkdown` is the text below the front matter. Bevel fills both for you.
- `[Reference("Speakers")] Speaker Speaker` links to the Speakers dataset. The key is `speakerId` in the front matter, and it matches the speaker's `Id`.
- `End` is a plain C# property. Use ordinary C# for anything you can compute.

The `[GroupByDate]` line on `Start` builds the `Days` group you use in step 4. Include it now.

### Write your sessions
Create one `.md` file per session in `Data/Sessions/`. The sample has eight. Copy them from [`samples/Bevel.Conference/Data/Sessions`](https://github.com/khalidabuhakmeh/bevel/tree/main/samples/Bevel.Conference/Data/Sessions), or write your own with the same front matter.

### Prove the link works
Add a sessions list to the bottom of `Pages/HomePage.razor`. The schedule page replaces it in the next step. The whole file now reads:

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

<h2>Sessions</h2>
<ul>
  @foreach (var session in Data.Sessions)
  {
    <li>
      @session.Start.ToString("ddd HH:mm") —
      <strong>@session.Title</strong> by @session.Speaker.Name
    </li>
  }
</ul>
```
:::

## Run the site

Save and refresh. You should see a list of sessions in time order. Each line shows the speaker's name, and you never wrote a lookup.

<Screenshot Src="/img/tutorial/sessions-light.png" Dark="/img/tutorial/sessions-dark.png" Alt="The home page with the hero, audience photo and the speakers list with monogram avatars, then a Sessions heading above a plain bulleted list of eight lines. Each line shows a day and time, the session title in bold, and the speaker name, from Wed 09:30 Keynote: Static First to Thu 15:00 Closing Panel." Caption="Step 3: sessions from Markdown, each with its speaker." />

> [!TRY]
> Change `speakerId: priya` to `speakerId: nobody` and save. The build fails and names the file and the missing key. A broken link in your data cannot reach your readers.

> [!NOTE]
> **Why it works this way.** Bevel reads the Markdown front matter and the raw body. It does not turn Markdown into HTML, because how you render it is your call. You do that in step 5.

Next: <xref:get-started/tutorial/schedule>.
