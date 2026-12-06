# Product

<!-- impeccable:product-schema 1 -->

## Platform

web

## Users

.NET developers who finish the Bevel docs tutorial ("Your first site") and open this project to compare it with their own. They run it with `dotnet run` or read the exported HTML, and want to see that a schedule, speaker pages, a venue block and a calendar feed are all derived from plain data files (YAML, Markdown, CSV, TOML, JSON Lines).

A second audience is anyone who only sees the rendered site. They should read it as a believable small conference site and still understand it is fictional.

## Product Purpose

"Bevel Conf 2027" is a fictional two-day conference in Lisbon that exists to teach Bevel. Success: a reader can follow the tutorial step by step and every page, list and link on the finished site traces to a short piece of code or a data file.

## Positioning

An ordinary ASP.NET Core app that exports static HTML. The conference shape of that: speakers in YAML, sessions in Markdown, sponsors in CSV, venue in TOML, announcements in JSON Lines, and an `.ics` feed generated from the sessions.

## Operating Context

- Live: `dotnet run` at http://localhost:5001. Static: `dotnet run -c Release -- --bevel-build` writes into `wwwroot/` (generated output is git-ignored; `css` is tracked).
- Works under a sub-path (`BEVEL_PATH_BASE=/bevel-conf`) with `BEVEL_SITE_URL` for absolute calendar URLs.

## Capabilities and Constraints

- **Fictional.** No tickets, no registration, no real sponsors (`example.com` links).
- **Data files are the source.** Names, times, rooms, sponsors, venue and announcements come only from `Data/`. The pages only format them.
- **Routes and data models are stable.** The docs tutorial quotes this code; changes to quoted regions must be mirrored there.
- **No JavaScript, no web fonts to download.** System font stacks, one stylesheet.
- **Photos are Unsplash photos**, stored locally with credits in the footer and README. No close-up faces, no real names or branding in frame, no runtime hotlinking.
- **Speakers are fictional, so there are no headshots.** Each speaker gets a monogram avatar; a `Photo` field is available for real people.
- **Readable dates.** Raw ISO values stay in `datetime=` attributes and never appear as text.

## Brand Commitments

- Shares the Bevel palette (ink, paper, citrine, mint) and the 45-degree cut with a hard offset shadow, used with restraint: the hero panel, the primary button and the session cards only.
- Conference voice: a printed program. Mono times, a clear day-by-day rhythm, short plain sentences.

## Evidence on Hand

- Two credited photographs, five invented speakers (monogram avatars), eight sessions over two days, four sponsors in three tiers, three announcements, one venue.

## Product Principles

1. Data first: every visible fact traces to a file in `Data/`.
2. Program, not poster: the schedule is the product; the home page gets you to it fast.
3. Quiet frame: the bevel marks the few things that matter.
4. Tutorial-stable: keep the code small and readable enough to quote.
