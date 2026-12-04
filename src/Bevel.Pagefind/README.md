# Bevel.Pagefind

> **Preview (pre-1.0):** optional [Pagefind](https://pagefind.app) search index for [Bevel](https://khalidabuhakmeh.github.io/bevel/). After a successful `--bevel-build` export it runs a pinned, SHA-256-verified Pagefind binary over the output. The binary is downloaded, not shipped in this package.

## Quick start

```bash
dotnet add package Bevel.Pagefind
```

```csharp
builder.Services.AddBevelPagefind(o => o.ForceLanguage = "en");
```

```razor
<PagefindSearch />
```

Export as usual (`dotnet run -- --bevel-build`); the index lands in `pagefind/` under the output folder.

Docs: [Bevel.Pagefind](https://khalidabuhakmeh.github.io/bevel/extensions/bevel-pagefind/), [options](https://khalidabuhakmeh.github.io/bevel/extensions/bevel-pagefind/options/), [development](https://khalidabuhakmeh.github.io/bevel/extensions/bevel-pagefind/development/), [binary](https://khalidabuhakmeh.github.io/bevel/extensions/bevel-pagefind/binary/) and [troubleshooting](https://khalidabuhakmeh.github.io/bevel/extensions/bevel-pagefind/troubleshooting/).

## Search during development

In Development, `dotnet run` serves the last index it built (kept in `obj/bevel/pagefind-dev`, which is gitignored) under `{PathBase}/pagefind/`. Build or refresh that index on demand with a throwaway export:

```bash
dotnet run -- --bevel-build --bevel-out obj/bevel/site-preview
```

The export step indexes the preview output and refreshes the dev copy. The first request logs `BEVEL116` once, with the age of the index. If no index has been built, the search UI shows its fallback message. The dev index is never served during export or in Production. There is no MSBuild target; run the command when you want fresh results.


## Pagefind version

```bash
export BEVEL_PAGEFIND_VERSION=1.7.0 BEVEL_PAGEFIND_SHA256=<64 hex characters>
```

> **Warning:** `<PagefindSearch />` and its UI are written against Pagefind 1.6.0. Another version may change the index or UI and break search without an export error (`BEVEL115`). Test it. See [Binary](https://khalidabuhakmeh.github.io/bevel/extensions/bevel-pagefind/binary/).
