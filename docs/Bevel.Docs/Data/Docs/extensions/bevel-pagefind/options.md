---
title: Options
seoTitle: "Bevel.Pagefind options and environment variables"
description: Every Bevel.Pagefind option, its default and the Pagefind flag it maps to, plus the BEVEL_PAGEFIND_* environment variables and which setting wins.
order: 2
since: "0.7"
---

Change these when the defaults do not fit your site, for example, to index a different language or skip the navigation.
Each option maps to a Pagefind flag.

```csharp title="Program.cs"
using Bevel.Pagefind;

builder.Services.AddBevelPagefind(o =>
{
    o.ForceLanguage = "en";
    o.ExcludeSelectors.Add("nav");
    o.Timeout = TimeSpan.FromMinutes(10);
});
```

Options are checked at startup. A bad value fails with [[BEVEL117]] before any export runs. You can call
`AddBevelPagefind` more than once. Bevel keeps one registration and applies every callback in order.

## Options

| Option                | Type            | Default                     | Pagefind flag                                                                   |
|-----------------------|-----------------|-----------------------------|---------------------------------------------------------------------------------|
| `Enabled`             | `bool`          | `true`                      | none. `false` skips indexing.                                                   |
| `OutputSubdirectory`  | `string`        | `pagefind`                  | `--output-subdir`. Relative, no `..`.                                           |
| `RootSelector`        | `string?`       | `null` (Pagefind's default) | `--root-selector`                                                               |
| `ExcludeSelectors`    | `IList<string>` | empty                       | `--exclude-selectors`, once per entry. Entries must not be blank.               |
| `Glob`                | `string?`       | `null` (Pagefind's default) | `--glob`                                                                        |
| `ForceLanguage`       | `string?`       | `null`                      | `--force-language`, for example `en`.                                           |
| `AdditionalArguments` | `IList<string>` | empty                       | Appended after the managed flags.                                               |
| `BinaryPath`          | `string?`       | `null`                      | none. A Pagefind executable you trust. Nothing is downloaded.                   |
| `CacheDirectory`      | `string?`       | `null` (per-user cache)     | none. Where downloaded binaries go.                                             |
| `Offline`             | `bool`          | `false`                     | none. Forbids network access.                                                   |
| `DevIndexDirectory`   | `string`        | `obj/bevel/pagefind-dev`    | none. Relative to the content root.                                             |
| `ServeDevIndex`       | `bool`          | `true`                      | none. Development only.                                                         |
| `Timeout`             | `TimeSpan`      | 5 minutes                   | none. Pagefind is stopped after this long ([[BEVEL114]]).                       |
| `Version`             | `string?`       | `null` (pinned `1.6.0`)     | none. See [Binary](xref:extensions/bevel-pagefind/binary#override-the-version). |
| `Sha256`              | `string?`       | `null`                      | none. 64 hex characters, for the release archive of your platform.              |

Bevel always passes `--site` itself. It points at your export folder.

## Environment variables

Environment variables work without a code change, which suits CI. When you set both, the environment wins.

**Precedence: environment variable, then option, then default.**

| Variable                          | Overrides        | Values                                                                                                                                      |
|-----------------------------------|------------------|---------------------------------------------------------------------------------------------------------------------------------------------|
| `BEVEL_PAGEFIND_PATH`             | `BinaryPath`     | Path to a Pagefind executable. Trusted as given.                                                                                            |
| `BEVEL_PAGEFIND_CACHE`            | `CacheDirectory` | Cache folder. See [cache safety](xref:reference/security#pagefind-binary-verification).                                                     |
| `BEVEL_PAGEFIND_OFFLINE`          | `Offline`        | `1`, `0`, `true` or `false`.                                                                                                                |
| `BEVEL_PAGEFIND_VERSION`          | `Version`        | A version such as `1.7.0` or `1.7.0-beta.1`.                                                                                                |
| `BEVEL_PAGEFIND_SHA256`           | `Sha256`         | 64 hex characters.                                                                                                                          |
| `BEVEL_PAGEFIND_ALLOW_UNVERIFIED` | none (env only)  | `1` or `true` runs an overridden version with no checksum. See [the checksum policy](xref:reference/security#pagefind-binary-verification). |

A boolean variable with any other value fails with [[BEVEL117]]. A blank variable counts as not set.

## What Pagefind never reads from your environment

Bevel makes the index depend on your options and nothing else.

- Every `PAGEFIND_*` environment variable is removed from the Pagefind process.
- Pagefind runs in an empty temporary folder, so it does not find a `pagefind.yml`, `pagefind.yaml`, `pagefind.toml` or
  `pagefind.json` in your project.

Configure all Pagefind settings through `BevelPagefindOptions` above. If you rely on a Pagefind config file, move its settings into
`AdditionalArguments`.

## AdditionalArguments

Use it for Pagefind flags that have no option, such as `--keep-index-url`.

```csharp title="Program.cs"
using Bevel.Pagefind;

builder.Services.AddBevelPagefind(o =>
{
    o.AdditionalArguments.Add("--keep-index-url");
});
```

| Form | Accepted? | Reason |
| --- | --- | --- |
| `--keep-index-url` | Yes | Valid `--flag`. |
| `--logfile=pagefind.log` | Yes | Valid `--flag=value` in one entry. |
| `-f` | No | Short flags are rejected ([[BEVEL117]]). |
| `"--logfile", "a.log"` | No | Split flag + value entries are rejected. |
| `--site`, `--output-subdir`, `--root-selector`, `--exclude-selectors`, `--glob`, `--force-language`, `--output-path`, `--service`, `--serve` | No | Managed flags — use the matching option above. |

Arguments run without a shell (no quoting needed) and are appended after managed flags. See the [Pagefind CLI reference](https://pagefind.app/docs/config-options/) for every flag.

## Related

- <xref:extensions/bevel-pagefind/binary>
- <xref:extensions/bevel-pagefind/troubleshooting>
