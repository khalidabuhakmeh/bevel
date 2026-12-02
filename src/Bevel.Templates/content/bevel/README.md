# My Bevel Site

A static site built with [Bevel](https://github.com/khalidabuhakmeh/bevel).

```bash
dotnet watch --no-hot-reload  # live pages, rebuild + reload on every edit
dotnet run -c Release -- --bevel-build   # export static HTML into wwwroot/
```

The export goes into `wwwroot/` (git-ignored; `wwwroot/css/` is kept). Deploy that folder to any static host.

- Site data: `Data/Site/site.json` (keep the title JSON-safe: no double quotes or backslashes).
- Pages: `Pages/*.razor`, mapped in `Program.cs` with `MapStatic`.
- Hosting under a sub-path (e.g. GitHub project pages)? Create the project with `--base-path /repo`.

More in the [Bevel docs](https://khalidabuhakmeh.github.io/bevel/).
