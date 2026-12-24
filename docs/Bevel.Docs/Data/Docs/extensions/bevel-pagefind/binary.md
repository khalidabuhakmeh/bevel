---
title: Binary
description: How Bevel.Pagefind gets and caches the Pagefind binary, how to build offline and in CI, and how to use your own binary or version.
order: 3
since: "0.7"
---

`Bevel.Pagefind` needs the native Pagefind executable to build the search index. By default it downloads the pinned
release (`v1.6.0`), checks its SHA-256 hash, and caches it locally.

```bash title="Terminal"
dotnet run -c Release -- --bevel-build
```

By default, `Bevel.Pagefind` resolves the binary in this order:

1. **Your explicit path** (`BEVEL_PAGEFIND_PATH` or `BinaryPath`). Used as-is without caching.
2. **A verified cached copy** (re-checked against its SHA-256 hash on every use).
3. **A verified download** from `github.com/Pagefind/pagefind`, cached for later runs.

<Screenshot Src="/img/bevel-pagefind/binary-resolution-light.png" Dark="/img/bevel-pagefind/binary-resolution-dark.png" Alt="Lookup order diagram showing BEVEL_PAGEFIND_PATH or BinaryPath checked first, then the verified user cache, then a SHA-256-verified download, with an Offline = true CI snippet." Caption="Binary lookup checks explicit path, cache, and pinned download—never system PATH." />

## Offline builds and CI

Set `BEVEL_PAGEFIND_OFFLINE=1` (or `Offline = true`) to disable network downloads. Bevel uses only a verified cached
copy and fails with [[BEVEL111]] if none is present.

On GitHub Actions, cache `~/.cache/bevel/pagefind` between runs. Create the directory with `0700` permissions first so
Bevel's cache check accepts it:

```yaml title=".github/workflows/docs.yml" nocompile
-   name: Prepare Pagefind cache dir (private, user-owned)
    run: |
        dir="$HOME/.cache/bevel/pagefind"
        mkdir -p -m 0700 "$dir"
        echo "BEVEL_PAGEFIND_CACHE=$dir" >> "$GITHUB_ENV"
-   uses: actions/cache@v4
    with:
        path: ~/.cache/bevel/pagefind
        key: pagefind-${{ runner.os }}-v1
-   name: Export the site
    run: dotnet run --project MySite -c Release -- --bevel-build
```

Bump the cache key (`v1`) whenever you change `BEVEL_PAGEFIND_VERSION`.

## Use your own binary

Point directly at a preinstalled Pagefind binary to skip downloading and caching:

```bash title="Terminal"
export BEVEL_PAGEFIND_PATH=/usr/local/bin/pagefind
```

```csharp title="Program.cs"
using Bevel.Pagefind;

builder.Services.AddBevelPagefind(o =>
    o.BinaryPath = "/usr/local/bin/pagefind");
```

The file must exist or export fails with [[BEVEL111]].

## Where the cache lives

| OS      | Default folder                                                 |
|---------|----------------------------------------------------------------|
| macOS   | `~/Library/Caches/bevel/pagefind`                              |
| Linux   | `$XDG_CACHE_HOME/bevel/pagefind`, or `~/.cache/bevel/pagefind` |
| Windows | `%LOCALAPPDATA%\bevel\pagefind`                                |

Override the folder with `BEVEL_PAGEFIND_CACHE` or `CacheDirectory`. Because the cache holds an executable, Bevel
requires the cache folder (and its parents) to be writable only by you (not world-writable folders like `/tmp/cache` or
`C:\cache`). Fix permission errors by placing the cache under your home directory with `chmod 700`. For full cache ACL,
symlink and network-host details, see <xref:reference/security#pagefind-binary-verification>.

## Supported platforms and proxy hosts

Bevel.Pagefind pins **v1.6.0** with built-in SHA-256 hashes for:

| Platform                          | Release asset                |
|-----------------------------------|------------------------------|
| macOS Apple silicon (`osx-arm64`) | `aarch64-apple-darwin`       |
| macOS Intel (`osx-x64`)           | `x86_64-apple-darwin`        |
| Linux x64 (`linux-x64`)           | `x86_64-unknown-linux-musl`  |
| Linux arm64 (`linux-arm64`)       | `aarch64-unknown-linux-musl` |
| Windows x64 (`win-x64`)           | `x86_64-pc-windows-msvc`     |
| Windows arm64 (`win-arm64`)       | `aarch64-pc-windows-msvc`    |

On other platforms, install Pagefind yourself and set `BEVEL_PAGEFIND_PATH`. Behind a corporate firewall, allow
`github.com`, `release-assets.githubusercontent.com` and `objects.githubusercontent.com` (standard `HTTP_PROXY`/
`HTTPS_PROXY`/`NO_PROXY` variables apply). On Windows, if antivirus software temporarily locks a newly downloaded
`pagefind.exe`, re-run the export or allowlist the cache folder.

## Override the version

> [!WARNING]
> **Other Pagefind versions may be incompatible.** `<PagefindSearch />` is tested against Pagefind `1.6.0`. Overriding
> the version logs [[BEVEL115]]; test your search UI after changing it.

```bash title="Terminal"
export BEVEL_PAGEFIND_VERSION=1.7.0
export BEVEL_PAGEFIND_SHA256=<64 hex characters>
```

```csharp title="Program.cs"
using Bevel.Pagefind;

builder.Services.AddBevelPagefind(o =>
{
    o.Version = "1.7.0";
    o.Sha256 = "<64 hex characters>";
});
```

Supplying your own `Sha256` is recommended; otherwise Bevel falls back to the GitHub release `.sha256` file with a
warning (or fails with [[BEVEL113]] when offline). Passing a mismatched `Sha256` for the built-in pinned version fails
with [[BEVEL112]]. For the full checksum policy and `BEVEL_PAGEFIND_ALLOW_UNVERIFIED`,
see <xref:reference/security#pagefind-binary-verification>.

## Related

- <xref:extensions/bevel-pagefind/options>
- <xref:extensions/bevel-pagefind/troubleshooting>
- <xref:reference/security#pagefind-binary-verification>
