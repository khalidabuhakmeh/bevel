---
title: Binary
description: How Bevel.Pagefind gets and verifies the Pagefind binary, where it caches it, how to build offline and in CI, and how to override the version safely.
order: 3
since: "0.7"
---

Bevel.Pagefind needs the Pagefind program to build the index. This page explains where it comes from and how to control that in CI or on a machine with no network.


```bash title="Terminal"
export BEVEL_PAGEFIND_CACHE="$HOME/.cache/bevel/pagefind"
mkdir -p -m 0700 "$BEVEL_PAGEFIND_CACHE"
dotnet run -- --bevel-build
```

Bevel needs a Pagefind executable. It does not ship one. It picks one in this order:

1. **Your explicit path.** `BEVEL_PAGEFIND_PATH` or `BinaryPath`. Bevel runs it as given and never caches it.
2. **A verified cached copy.** Bevel re-checks its hash on every use.
3. **A download.** Bevel fetches the pinned release from `github.com/Pagefind/pagefind`, verifies its SHA-256 and caches it.

Bevel never runs a binary it could not verify, except one you point at yourself.

## Pinned version and platforms

Bevel.Pagefind is tested with Pagefind **v1.6.0** and carries the SHA-256 of each release archive.

| Platform | Release asset |
| --- | --- |
| macOS, Apple silicon (`osx-arm64`) | `aarch64-apple-darwin` |
| macOS, Intel (`osx-x64`) | `x86_64-apple-darwin` |
| Linux x64 (`linux-x64`) | `x86_64-unknown-linux-musl` |
| Linux arm64 (`linux-arm64`) | `aarch64-unknown-linux-musl` |
| Windows x64 (`win-x64`) | `x86_64-pc-windows-msvc` |
| Windows arm64 (`win-arm64`) | `aarch64-pc-windows-msvc` |

The Linux builds are static (musl), so they run on any distribution. On other platforms, install Pagefind yourself and set `BEVEL_PAGEFIND_PATH`. Without it, the build fails with [[BEVEL111]].

## Network access

Downloads use a private HTTPS client that Bevel creates itself. It follows redirects only to GitHub release hosts, so if a corporate firewall or proxy filters traffic, allow these hosts:

- `github.com`
- `release-assets.githubusercontent.com`
- `objects.githubusercontent.com`

The client uses your system proxy settings. On macOS and Linux that includes the `HTTPS_PROXY`, `HTTP_PROXY` and `NO_PROXY` environment variables. A redirect to any other host fails the download. If your proxy blocks GitHub, fill the cache from another machine or set `BEVEL_PAGEFIND_PATH`.

## Where the cache lives

| OS | Default folder |
| --- | --- |
| macOS | `~/Library/Caches/bevel/pagefind` |
| Linux | `$XDG_CACHE_HOME/bevel/pagefind`, or `~/.cache/bevel/pagefind` |
| Windows | `%LOCALAPPDATA%\bevel\pagefind` |

Inside it, each binary sits at `{version}/{rid}/`, next to an `entry.json` that records the hashes. Set another folder with `BEVEL_PAGEFIND_CACHE` or `CacheDirectory`.

## Cache safety

A cached binary is code you run, so the cache must be a place nobody else can write to. Bevel checks the cache folder **and every parent folder up to the root**, and fails closed with [[BEVEL111]] if one is unsafe.

On macOS and Linux, each folder must:

- be a real directory, owned by you or root,
- not be writable by group or others (the sticky bit on a root-owned folder such as `/tmp` is allowed),
- not be a symbolic link (root-owned aliases directly under `/`, such as `/var`, are followed).

The binary itself must be a regular file under the same rules.

Fix an unsafe path by making the folder private, or by choosing a folder under your home directory:

```bash title="Terminal"
chmod 700 "$HOME/.cache/bevel/pagefind"
export BEVEL_PAGEFIND_CACHE="$HOME/.cache/bevel/pagefind"
```

A shared, world-writable folder such as `/tmp/cache` is rejected. A binary Bevel cannot trust is a binary it does not run.

## Offline builds and CI

Set `BEVEL_PAGEFIND_OFFLINE=1` (or `Offline = true`) to forbid the network. Bevel then uses only a verified cached copy and fails with [[BEVEL111]] if there is none. Run once online to fill the cache, or point `BEVEL_PAGEFIND_PATH` at an installed binary.

On CI, keep the cache between runs. This is the step list the Bevel docs workflow uses on GitHub Actions. The `mkdir -m 0700` matters: the cache action restores files, and the folder has to be private first.

```yaml title=".github/workflows/docs.yml" nocompile
- name: Prepare Pagefind cache dir (private, user-owned)
  run: |
    dir="$HOME/.cache/bevel/pagefind"
    mkdir -p -m 0700 "$dir"
    echo "BEVEL_PAGEFIND_CACHE=$dir" >> "$GITHUB_ENV"
- uses: actions/cache@v4
  with:
    path: ~/.cache/bevel/pagefind
    key: pagefind-${{ runner.os }}-v1
- name: Export the site
  run: dotnet run --project MySite -c Release -- --bevel-build
```

Change the cache key (`v1` here) when you change `BEVEL_PAGEFIND_VERSION`, so CI fetches the new version.

## Use your own binary

```bash title="Terminal"
export BEVEL_PAGEFIND_PATH=/usr/local/bin/pagefind
```

Or in code:

```csharp title="Program.cs"
builder.Services.AddBevelPagefind(o =>
    o.BinaryPath = "/usr/local/bin/pagefind");
```

Bevel trusts this path as given. It does not verify the file, does not cache it and logs that it is user-supplied. The file must exist, or you get [[BEVEL111]].

## Override the version

> [!WARNING]
> **Other Pagefind versions may be incompatible.** `<PagefindSearch />` and its UI files are written against Pagefind `1.6.0`. A different version can change the index format or the UI, and search can break without an export error. Bevel logs [[BEVEL115]] whenever you override. Test your search after any change.

```bash title="Terminal"
export BEVEL_PAGEFIND_VERSION=1.7.0
export BEVEL_PAGEFIND_SHA256=<64 hex characters>
```

Or in code:

```csharp title="Program.cs"
builder.Services.AddBevelPagefind(o =>
{
    o.Version = "1.7.0";
    o.Sha256 = "<64 hex characters>";
});
```

The pinned version ignores a `Sha256` that differs from the built-in hash and fails with [[BEVEL112]], so you cannot weaken it by accident.

### Checksum policy

For any version other than the pinned one, Bevel looks for a checksum in this order and stops at the first match:

1. **Your hash.** `BEVEL_PAGEFIND_SHA256` or `Sha256`, for the archive of your platform. This is the strongest option, because you chose it.
2. **The publisher's `.sha256` file** from the same GitHub release. Bevel uses it and logs a warning that the binary is not independently pinned. If someone tampered with the release, they could change both files.
3. **Nothing.** The build fails with [[BEVEL113]]. Offline mode skips step 2, because it forbids the fetch.

> [!CAUTION]
> `BEVEL_PAGEFIND_ALLOW_UNVERIFIED=1` runs a version with no checksum at all. Nothing checks the binary, and it runs on your machine with your permissions. Bevel logs this as an error on every build. Use it only on a throwaway machine, and prefer supplying a hash.

## Windows notes

- The Windows release is a `.tar.gz` that contains `pagefind.exe`. Bevel extracts just that file.
- The default cache is `%LOCALAPPDATA%\bevel\pagefind`. For a custom folder, Bevel reads the folder's permissions (its ACL) and each parent's. The folder must not let other users modify, delete, or take ownership of it. A folder under your profile passes. A folder such as `C:\cache` that gives `Users` write access does not, and fails with [[BEVEL111]].
- Folders must not be reparse points (symbolic links or junctions).
- Antivirus or SmartScreen can scan or hold a freshly downloaded `pagefind.exe` for a moment. If the build fails right after a download, run it again, or add the cache folder to your scanner's allowlist.
- Keep the cache path short. Deep paths can hit Windows path length limits.

## Related

- <xref:extensions/bevel-pagefind/options>
- <xref:extensions/bevel-pagefind/troubleshooting>
