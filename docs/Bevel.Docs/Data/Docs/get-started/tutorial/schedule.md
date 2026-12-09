---
title: 4. Schedule grouped by day
seoTitle: "Group content by date in Bevel"
description: Use the Days group Bevel builds from each session's start time to render a schedule page.
order: 4
since: "0.1"
---

You never wrote code to split sessions by day. The `[GroupByDate]` attribute on `Session.Start` made Bevel build a `Days` group for you. This step shows it on a page.

<<< @/samples/Bevel.Conference/Pages/SchedulePage.razor#schedule-days title="Pages/SchedulePage.razor"

::: steps
### Build a card
Create `Components/SessionCard.razor`. One card shows one session. It takes a `Session` as a parameter:

```razor title="Components/SessionCard.razor"
<article class="session">
  <p class="when">
    @Session.Start.ToString("HH:mm") –
    @Session.End.ToString("HH:mm") · @Session.Room
  </p>
  <h3>@Session.Title</h3>
  <p class="by">
    <SpeakerAvatar Speaker="Session.Speaker" Size="24"/>
    @Session.Speaker.Name
  </p>
  <p>@Session.Summary</p>
</article>

@code {
  [Parameter] [EditorRequired]
  public Session Session { get; set; } = default!;
}
```

The card shows the speaker's avatar next to the name. You turn the title and the name into links in step 5.

### Write the schedule page
Create `Pages/SchedulePage.razor`. This is the whole file. The `@code` block at the bottom tells the layout which menu link is the current page. You add that piece next:

<<< @/samples/Bevel.Conference/Pages/SchedulePage.razor title="Pages/SchedulePage.razor"

Each group has `Text` (the label, such as "Wednesday, May 12"), `Value`, `Count` and `Items`.

### Remember the current page
A menu should show where you are. A page and the layout do not know about each other, so give them a small shared object. Create `Components/CurrentPage.cs`:

<<< @/samples/Bevel.Conference/Components/CurrentPage.cs title="Components/CurrentPage.cs"

A page calls `Current.Set("schedule")`. The layout listens for `Changed` and draws the matching link as the current one. Register the class in `Program.cs` in the next step. It is scoped, so every exported page gets its own copy.

### Map the schedule page
Add the schedule route to `Program.cs`, after the home route. Also add a `using` for the `Components` folder and register `CurrentPage`. The file now reads:

```csharp title="Program.cs" nocompile
using Bevel.Conference.Components;
using Bevel.Conference.Pages;

var builder = WebApplication.CreateBuilder(args);

// Lets a page mark its nav item as current.
builder.Services.AddScoped<CurrentPage>();

builder.AddBevel();

var app = builder.Build();

app.UseStaticFiles();

app.MapStatic<HomePage>("/");
app.MapStatic<SchedulePage>("/schedule");

app.Run();
```

### Add a menu link
Add a `<nav>` inside the header of `Components/MainLayout.razor`, after the brand link. Inject `CurrentPage`, mark the link with `aria-current="page"` when the schedule is the current page, and re-render when it changes. The whole file now reads:

```razor title="Components/MainLayout.razor"
@inherits LayoutComponentBase
@inject ISiteData Data
@inject ISiteLinks Links
@inject CurrentPage Current
@implements IDisposable

<!DOCTYPE html>
<html lang="en">
<head>
  <meta charset="utf-8"/>
  <meta name="viewport"
        content="width=device-width, initial-scale=1.0"/>
  <meta name="description" content="@Data.Site.Description"/>
  <link rel="stylesheet" href="@Links.Asset("/css/site.css")"/>
  <SectionOutlet SectionName="head"/>
</head>
<body>
<header class="site-header">
  <a class="brand" href="@(Links.To<HomePage>())">
    Bevel Conf <span>2027</span>
  </a>
  <nav aria-label="Main">
    <a href="@(Links.To<SchedulePage>())"
       aria-current="@(Current.Key == "schedule"
                       ? "page" : null)">Schedule</a>
  </nav>
</header>
<main>
  @Body
</main>
<footer class="site-footer">
  <p>@Data.Site.Title · @Data.Site.City · Made with
    <a href="https://github.com/khalidabuhakmeh/bevel">Bevel</a></p>
  <p class="fine">
    A fictional conference. Nothing here is for sale.
  </p>
  <p class="fine">Photos by
    <a href="https://unsplash.com/@@typegon">Kevin Gonzalez</a>
    and <a href="https://unsplash.com/@@novaspark">yanzheng xia</a>
    on <a href="https://unsplash.com">Unsplash</a>, used under the
    <a href="https://unsplash.com/license">Unsplash License</a>.
    They are illustrative, not of the fictional venue.</p>
</footer>
</body>
</html>

@code {
  // A page tells CurrentPage which nav item it is.
  // Re-render so the nav shows it.
  protected override void OnInitialized()
      => Current.Changed += OnChanged;

  private void OnChanged() => InvokeAsync(StateHasChanged);

  public void Dispose() => Current.Changed -= OnChanged;
}
```

The stylesheet draws a link with `aria-current="page"` as the current one, and screen readers announce it the same way.

### Drop the sessions list from the home page
The schedule replaces the list you added to `Pages/HomePage.razor` in step 3. Delete the `<h2>Sessions</h2>` heading and the `<ul>` under it. The home page is back to the hero and the speakers.
:::

## Run the site

Open `/schedule`. You should see two day headings, "Wednesday, May 12" and "Thursday, May 13", with session cards under each.

<Screenshot Src="/img/tutorial/schedule-light.png" Dark="/img/tutorial/schedule-dark.png" Alt="The Schedule page. The header has a Schedule link marked as the current page. Two day headings, Wednesday, May 12 and Thursday, May 13, each sit above four session cards showing time range, room, title, the speaker with a small monogram avatar, and summary. The footer carries the photo credit." Caption="Step 4: the schedule, grouped by day without a line of grouping code." />

> [!TRY]
> Move one session to another date in its front matter. It jumps to the right day. Give a session a third date and a third day appears.

> [!NOTE]
> **Why it works this way.** Groups are part of the prebuild. They are computed once at build time, and `Items` are the same objects that are in `Data.Sessions`.

Next: <xref:get-started/tutorial/detail-pages>.
