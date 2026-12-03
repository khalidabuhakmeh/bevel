---
title: 5. A page per session and speaker
description: Map one route to a whole list and get a page for every session and speaker, with Markdown rendered by Bevel.Markdown.
order: 5
since: "0.1"
---

```csharp
app.MapStatic<SessionPage>(
    "/sessions/{Slug}",
    (ISiteData data) => data.Sessions);
app.MapStatic<SpeakerPage>(
    "/speakers/{Id}",
    (ISiteData data) => data.Speakers);
```

Two lines make thirteen pages: eight sessions and five speakers. Bevel renders one page for each item in the list.

::: steps
### Map the routes
The handlers ask for `ISiteData`, so `Program.cs` needs a `using` for `Bevel.Conference.Data`. Add both routes after the schedule route. The file now reads:

```csharp title="Program.cs" nocompile
using Bevel.Conference.Data;
using Bevel.Conference.Pages;

var builder = WebApplication.CreateBuilder(args);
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

```bash
dotnet add package Bevel.Markdown
```

Configure it in one shared method, so the build and the running app use the same setup (see <xref:extensions/bevel-markdown>):

<<< @/samples/Bevel.Conference/Data/SiteMarkdown.cs title="Data/SiteMarkdown.cs"

Call it from `Program.cs`, before `AddBevel`:

```csharp title="Program.cs" nocompile
var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSiteMarkdown();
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
Create `Pages/SessionPage.razor`. This is the whole file. The `@code` block at the bottom is how the page receives its session:

<<< @/samples/Bevel.Conference/Pages/SessionPage.razor title="Pages/SessionPage.razor"

> [!WARNING]
> Keep the parentheses in `href="@(Links.To<SchedulePage>())"`. Without them Razor fails with CS8974. Calls with an argument, such as `@Links.To(speaker)`, need no parentheses.

### Write the speaker page
Create `Pages/SpeakerPage.razor` the same way. It receives a `Speaker` instead:

<<< @/samples/Bevel.Conference/Pages/SpeakerPage.razor title="Pages/SpeakerPage.razor"

It lists the sessions that belong to this speaker with a plain LINQ `Where`.

### Link to the new pages
Now you can link to them. Replace `Components/SessionCard.razor` with this version. It adds `@inject ISiteLinks Links` and two links:

<<< @/samples/Bevel.Conference/Components/SessionCard.razor title="Components/SessionCard.razor"

In `Pages/HomePage.razor`, inject `ISiteLinks` and make each speaker's name a link. The top of the file and the speakers list now read:

```razor title="Pages/HomePage.razor"
@layout MainLayout
@inject ISiteData Data
@inject ISiteLinks Links

<h2>Speakers</h2>
<ul class="speakers">
  @foreach (var speaker in Data.Speakers)
  {
    <li>
      <a href="@Links.To(speaker)">
        <strong>@speaker.Name</strong>
      </a>
      <span>@speaker.Role</span>
    </li>
  }
</ul>
```

Keep the rest of the file (the `head` section, the hero and the sessions list) as it was.
:::

## Run it

Open the schedule and click a session title. You should land on a session page with the time, the room, the speaker's name and the talk text. Click the speaker.

<Screenshot Src="/img/tutorial/session-page.png" Alt="A session page for From Forty Minutes to Forty Seconds with a time and room line, a title, the speaker Priya Raman and two paragraphs of text." Caption="Step 5: a session page. The text is Markdown rendered by Bevel.Markdown." />

<Screenshot Src="/img/tutorial/speaker-page.png" Alt="A speaker page for Priya Raman with her role, handle, bio and a list of her sessions." Caption="Step 5: a speaker page that lists the speaker's sessions." />

Try it: add a new session file, save, and open `/sessions/your-file-name`. It exists.

> [!NOTE]
> **Why it works this way.** Routes live in `MapStatic` and nowhere else. `Links.To(session)` asks Bevel for the URL, so slugs always match. If a link points at a page that does not exist, the export fails, so a broken internal link never ships. See <xref:pages/page-per-item> and <xref:pages/links>.

Next: <xref:get-started/tutorial/calendar-feed>.
