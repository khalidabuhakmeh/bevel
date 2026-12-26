---
title: Troubleshooting
seoTitle: "Bevel.Pagefind troubleshooting"
description: Fix Bevel.Pagefind errors BEVEL111 to BEVEL117, and the common problems with missing search, broken links under a subpath, and strict CSP.
order: 4
since: "0.7"
---

If search is missing after an export, or the build fails with a `BEVEL11x` code, start with the export log. The commands
and fixes are below.

```bash title="Terminal"
dotnet run -- --bevel-build --bevel-out obj/bevel/site-preview
```

Every Bevel.Pagefind diagnostic links to its [diagnostic page](xref:reference/diagnostics):

| Code | Severity | Meaning |
| --- | --- | --- |
| [[BEVEL111]] | Error | Binary unavailable, offline with empty cache, or unsafe cache path. |
| [[BEVEL112]] | Error | Download or cache SHA-256 mismatch. |
| [[BEVEL113]] | Error | Version override has no checksum. |
| [[BEVEL114]] | Error | Pagefind exited non-zero or timed out. |
| [[BEVEL115]] | Warning | Using a non-pinned Pagefind version. |
| [[BEVEL116]] | Info | Development is serving a stale snapshot index. |
| [[BEVEL117]] | Error | Invalid `BevelPagefindOptions` or env var value. |

## BEVEL111: binary is not available

Bevel has no usable Pagefind binary. Common causes:

- Your platform has no pinned release.
  See [supported platforms](xref:extensions/bevel-pagefind/binary#supported-platforms-and-proxy-hosts).
- Offline mode is on, and the cache is empty.
- The download failed (no network, a proxy, GitHub unreachable).
- The cache folder is not safe. The message says which folder and why.
- Your `BEVEL_PAGEFIND_PATH` file does not exist.

Fix: run once with network access to fill the cache, point `BEVEL_PAGEFIND_PATH` at a binary you trust, or make the
cache private. See [cache safety](xref:reference/security#pagefind-binary-verification).

## BEVEL112: checksum mismatch

A download or cached file did not match its expected SHA-256. Bevel discarded it. Delete the cache folder and build
again. If it keeps failing, check your network or proxy. A `Sha256` you set for the pinned version must equal the
built-in one. Remove it, or use `BEVEL_PAGEFIND_PATH`.

## BEVEL113: version override is not verified

You asked for a version other than `1.6.0`, and Bevel found no checksum. Supply `BEVEL_PAGEFIND_SHA256`, or accept the
risk with `BEVEL_PAGEFIND_ALLOW_UNVERIFIED=1`.
Read [the checksum policy](xref:reference/security#pagefind-binary-verification) first.

## BEVEL114: Pagefind failed

Pagefind exited with an error or ran longer than `Timeout`. The message shows the exit code and the last lines of its
output.

- `no files found to index`: your `Glob` or `RootSelector` matches nothing, or no page has `data-pagefind-body` where
  you expect one.
- A flag error: check `AdditionalArguments`.
- A timeout: raise `Timeout`.
- A link in the output folder: remove the symbolic link and export again. Bevel will not index through links.

## BEVEL115: version may be incompatible

A warning. You overrode the version, so the index or the search UI may not work. Remove the override, or test search in
a browser. See [override the version](xref:extensions/bevel-pagefind/binary#override-the-version).

## BEVEL116: serving a stale index

Information, not a problem. `dotnet watch` serves the last built index. Refresh it with
`dotnet run -- --bevel-build --bevel-out obj/bevel/site-preview`, or set `ServeDevIndex` to `false`.
See [Development](xref:extensions/bevel-pagefind/development).

## BEVEL117: invalid options

An option has a bad value. Fix the one the message names. Rejected values include a rooted or `..` `OutputSubdirectory`,
a blank `ExcludeSelectors` entry, managed flags in `AdditionalArguments`, a zero `Timeout`, a malformed `Version`, a
`Sha256` that is not 64 hex characters, and a bad `BEVEL_PAGEFIND_*` boolean.
See [Options](xref:extensions/bevel-pagefind/options).

## Search says it's available on the published site

You are on `dotnet watch`, and no index has been built. Run the refresh command above and reload. On a deployed site,
check that `pagefind/` exists in your output (or that `OutputSubdirectory` matches), and that your host serves `.pf_*`,
`.pagefind` and `.wasm` files.

## Search works locally but links 404 under a subpath

Pagefind writes result links relative to the export root. Under `/blog` they need the prefix. `<PagefindSearch />`
handles this. A search UI you wrote yourself must set `baseUrl`:

```javascript title="wwwroot/js/search.js" nocompile
await pagefind.options({baseUrl: "/blog/"});
```

Use the same path base you set for Bevel.
See [where the index lives](xref:extensions/bevel-pagefind#where-the-index-lives).

## CSP blocks the search script

`<PagefindSearch />` has a small inline module script. A strict `script-src` blocks it. Pass your per-request nonce:

```razor title="Components/Layout.razor" nocompile
<PagefindSearch Nonce="@nonce" />
```

The component puts the nonce on the script and on the stylesheet link it creates. Also allow `'wasm-unsafe-eval'` in `script-src` for Pagefind WebAssembly, and `worker-src 'self' blob:` if you restrict Web Workers:

```text title="Content-Security-Policy header"
script-src 'self' 'nonce-<token>' 'wasm-unsafe-eval';
worker-src 'self' blob:
```

See Pagefind's [hosting guide](https://pagefind.app/docs/hosting/) for details.

## Related

- <xref:reference/diagnostics>
- <xref:extensions/bevel-pagefind/binary>
