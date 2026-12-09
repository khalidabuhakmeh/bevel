---
title: 5. A page per session and speaker
seoTitle: "Generate a page per item with Bevel MapStatic"
description: Map one route to a whole list and get a page for every session and speaker, with Markdown rendered by Bevel.Markdown.
order: 5
since: "0.1"
---

Two lines make thirteen pages: eight sessions and five speakers. Bevel renders one page for each item in the list.

```csharp
app.MapStatic<SessionPage>(
    "/sessions/{Slug}",
    (ISiteData data) => data.Sessions);
app.MapStatic<SpeakerPage>(
    "/speakers/{Id}",
    (ISiteData data) => data.Speakers);
```

::: steps
### Map the routes
The handlers ask for `ISiteData`, so `Program.cs` needs a `using` for `Bevel.Conference.Data`. Add both routes after the schedule route. The file now reads:

```csharp title="Program.cs" nocompile
using Bevel.Conference.Components;
using Bevel.Conference.Data;
using Bevel.Conference.Pages;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddScoped<CurrentPage>();

builder.AddBevel();

var app = builder.Build();

app.UseStaticFiles();

app.MapStatic<HomePage>("/");
app.MapStatic<SchedulePage>("/schedule");

// One page per item: {Slug} is filled from each
// session's Slug property.
app.MapStatic<SessionPage>(
    "/sessions/{Slug}",
    (ISiteData data) => data.Sessions);

app.MapStatic<SpeakerPage>(
    "/speakers/{Id}",
    (ISiteData data) => data.Speakers);

app.Run();
```

`{Slug}` is filled from each session's `Slug` property. `{Id}` is filled from each speaker's `Id`. The page receives the item as a typed parameter.

### Render the Markdown
Bevel gives you the raw Markdown. The optional `Bevel.Markdown` package renders it, so you do not have to set up Markdig yourself. Add it:

```bash title="Terminal"
dotnet add package Bevel.Markdown
```

Configure it in one shared method, so the build and the running app use the same setup (see <xref:extensions/bevel-markdown>):

<<< @/samples/Bevel.Conference/Data/SiteMarkdown.cs title="Data/SiteMarkdown.cs"

Call it from `Program.cs`, before `AddBevel`:

```csharp title="Program.cs" nocompile
var builder = WebApplication.CreateBuilder(args);

// Render time: <MarkdownContent> needs IBevelMarkdown.
builder.Services.AddSiteMarkdown();

builder.Services.AddScoped<CurrentPage>();

builder.AddBevel();
```

Add the package namespace to the end of `_Imports.razor`, so every component can use `<MarkdownContent>`:

```razor title="_Imports.razor"
@using Microsoft.AspNetCore.Components
@using Microsoft.AspNetCore.Components.Web
@using Microsoft.AspNetCore.Components.Sections
@using Bevel
@using Bevel.Conference
@using Bevel.Conference.Data
@using Bevel.Conference.Components
@using Bevel.Conference.Pages
@using Bevel.Markdown
```

The session page below renders the text with `<MarkdownContent Content="@Session.RawMarkdown" />`.

### Write the session page
Create `Pages/SessionPage.razor`. The `@code` block at the bottom is how the page receives its session:

```razor title="Pages/SessionPage.razor"
@layout MainLayout
@inject ISiteData Data
@inject ISiteLinks Links

<SectionContent SectionName="head">
  <title>@Session.Title — @Data.Site.Title</title>
  <meta name="description" content="@Session.Summary"/>
</SectionContent>

<p class="crumb">
  <a href="@(Links.To<SchedulePage>())">← Schedule</a>
</p>
<p class="when">
  @Session.Start.ToString("dddd, MMMM d") ·
  @Session.Start.ToString("HH:mm") –
  @Session.End.ToString("HH:mm") ·
  @Session.Room
</p>
<h1>@Session.Title</h1>
<p class="by">
  with <SpeakerAvatar Speaker="Session.Speaker" Size="28"/>
  <a href="@Links.To(Session.Speaker)">@Session.Speaker.Name</a>,
  @Session.Speaker.Role
</p>

<MarkdownContent Content="@Session.RawMarkdown" Class="@null"/>

@code {
  [Parameter] [EditorRequired]
  public Session Session { get; set; } = default!;
}
```

The sample's [`SessionPage.razor`](https://github.com/khalidabuhakmeh/bevel/blob/main/samples/Bevel.Conference/Pages/SessionPage.razor) also adds JSON-LD for search engines with `Bevel.StructuredData`. The tutorial leaves it out, so you don't need that package. See <xref:extensions/bevel-structureddata>.

> [!WARNING]
> Keep the parentheses in `href="@(Links.To<SchedulePage>())"`. Without them Razor fails with CS8974. Calls with an argument, such as `@Links.To(speaker)`, need no parentheses.

### Write the speaker page
Create `Pages/SpeakerPage.razor` the same way. It receives a `Speaker` instead:

<<< @/samples/Bevel.Conference/Pages/SpeakerPage.razor title="Pages/SpeakerPage.razor"

It lists the sessions that belong to this speaker with a plain LINQ `Where`. A large avatar sits next to the name. The session page and the session card use the same `SpeakerAvatar` component at smaller sizes, so a speaker looks the same everywhere.

### Link to the new pages
Now you can link to them. Replace `Components/SessionCard.razor` with this version. It adds `@inject ISiteLinks Links` and two links:

<<< @/samples/Bevel.Conference/Components/SessionCard.razor title="Components/SessionCard.razor"

In `Pages/HomePage.razor`, make each speaker's name a link. The page already injects `ISiteLinks`. The speakers list now reads:

```razor title="Pages/HomePage.razor"
<h2>Speakers</h2>
<ul class="speakers">
  @foreach (var speaker in Data.Speakers)
  {
    <li>
      <SpeakerAvatar Speaker="speaker" Size="40"/>
      <a href="@Links.To(speaker)">
        <strong>@speaker.Name</strong>
      </a>
      <span>@speaker.Role</span>
    </li>
  }
</ul>
```

Keep the rest of the file (the `head` section, the hero and the banner) as it was.
:::

## Run the site

Open the schedule and click a session title. You should land on a session page with the time, the room, the speaker's name and the talk text. Click the speaker.

<Screenshot Src="/img/tutorial/session-page-light.png" Dark="/img/tutorial/session-page-dark.png" Alt="A session page for From Forty Minutes to Forty Seconds. A back link to the schedule sits above a line with the date, time and room, then the title, the speaker Priya Raman as a link with a small monogram avatar and her role, and two paragraphs of text." Caption="Step 5: a session page. The text is Markdown rendered by Bevel.Markdown." />

<Screenshot Src="/img/tutorial/speaker-page-light.png" Dark="/img/tutorial/speaker-page-dark.png" Alt="A speaker page for Priya Raman with a back link to the home page, a large PR monogram tile beside her name, her role and handle, a short bio, and a Sessions heading above one card for her talk, From Forty Minutes to Forty Seconds." Caption="Step 5: a speaker page that lists the speaker's sessions." />

> [!TRY]
> Add a new session file, save, and open `/sessions/your-file-name`. It exists.

> [!NOTE]
> **Why it works this way.** Routes live in `MapStatic` and nowhere else. `Links.To(session)` asks Bevel for the URL, so slugs always match. If a link points at a page that does not exist, the export fails, so a broken internal link never ships. See <xref:pages/page-per-item> and <xref:pages/links>.

Next: <xref:get-started/tutorial/calendar-feed>.
