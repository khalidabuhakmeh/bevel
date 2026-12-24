---
title: Security and trust boundaries
description: Export trust boundaries, scoped symlink rules, dev tools loopback and DNS-rebinding defenses, and Pagefind binary verification.
order: 7
label: Advanced
labelTone: ink
---

This page documents Bevel's security assumptions and safety boundaries across static exports, asset folders, dev tools
and downloaded binaries.

## Export trust boundary

Before writing, Bevel validates planned output paths, resolves the output directory's physical location (following
symbolic links and reparse points), and refuses unsafe targets: filesystem roots, your home directory, the content root
or its ancestors, ancestors of the web root, symbolic links, targets resolving through links into protected roots, or
directories containing `*.csproj`, `*.sln`, `*.slnx` or `.git`.

Bevel repeats the physical-location check before creating the directory, after taking `.bevel-output.lock`, before
writing the journal, and before committing, stopping if the location changed.

Those checks narrow the window for a concurrent swap, but cannot completely close it because .NET file APIs are
path-based rather than OS handle-relative. **Export only into a directory tree that no untrusted user or process can
write to while the export runs**, and run exports as an ordinary (non-elevated) user.

## Symlink policy

Symlinks and Windows reparse points have legitimate uses (for example, macOS aliases `/tmp` and `/var` into `/private`,
and build caches sometimes live on another volume). Bevel scopes symlink rules by boundary rather than banning them
globally:

- **Asset folders (`AssetFolders`).** Links below the configured source folder are never followed, so a linked file
  cannot publish content from outside the folder. Linked files return `404`, are skipped on export, and log once. The
  source folder itself may be a link. See <xref:pages/images>.
- **Static export.** The output directory itself cannot be a link, and physical paths are checked so exports cannot
  target protected roots. Safe linked ancestors are allowed within a trusted output tree. See <xref:deploy/exporting>.
- **Image cache (`obj/bevel-images`).** Treated as trusted build output; Bevel does not inspect every path component for
  links. If you redirect `obj` or the cache elsewhere, ensure the target is not writable by untrusted processes during a
  build. See <xref:extensions/bevel-images/setup>.

## Dev tools security model

Dev tools read build and route metadata, so Bevel restricts where and how they run:

- **Development only.** Outside the `Development` environment, and during every export, dev tools are neither registered
  nor served. Exported HTML is byte-for-byte identical with dev tools on or off.
- **Loopback only by default.** Requests from non-loopback addresses return a bare `404`.
- **Host allowlist (DNS-rebinding defense).** Even loopback requests must carry a `Host` header of `localhost`,
  `127.0.0.1`, `[::1]` or `*.localhost`. An attacker domain that resolves to `127.0.0.1` still sends the attacker
  hostname in `Host` and is rejected.
  See [OWASP DNS Rebinding](https://wstg.owasp.org/latest/15-Client-side/19-DNS_Rebinding/).
- **Required header and no CORS.** `/_bevel/api/v1` requires `X-Bevel-DevTools: 1` and never approves CORS preflight
  (`OPTIONS`) requests, preventing cross-origin browser scripts from calling or reading the API.
- **Read-only and allowlisted.** Only `GET` and `HEAD` are accepted. Panels return named, sanitized fields and never
  return environment variables, configuration values, connection strings, absolute file paths or site content. Build
  info omits author emails and strips credentials from repository URLs.
- **Local DOM reads and Shadow DOM.** Head tags and social card images shown in the toolbar are read locally in your
  browser DOM and are never sent to the server API. The toolbar uses a closed shadow root to isolate styles from your
  page CSS (this is style encapsulation, not a secrecy boundary) and loads images only from your own origin.
- **Response headers and isolation.** Responses send `Cache-Control: no-store`, `X-Content-Type-Options: nosniff`,
  `Referrer-Policy: no-referrer`, frame protection, and a strict Content Security Policy on `/_bevel`. Failing or slow
  panels are isolated and log [[BEVEL129]].
- **Live-reload SSE (`/_bevel/live`).** Strictly loopback- and `Host`-gated like `/_bevel`, emits only reload/asset
  event names and diagnostic summaries (never file contents), caps concurrent clients, and is never registered outside
  `Development` or during `--bevel-build`.

For remote container access (`AllowRemote` and `AllowedHosts`),
see <xref:help/dev-tools#reach-dev-tools-from-a-container>.

## Pagefind binary verification

`Bevel.Pagefind` executes a native Pagefind binary during export and verifies both the archive and its cache path before
running it:

- **Pinned release hashes.** Downloads use an isolated HTTPS client that only follows redirects to GitHub release hosts
  (`github.com`, `release-assets.githubusercontent.com`, `objects.githubusercontent.com`) and verifies the archive
  against the pinned SHA-256 hash.
- **Cache path safety.** Bevel checks the cache directory and every parent directory up to the root, failing closed
  with [[BEVEL111]] if any folder is writable by other users or is a non-root symlink/reparse point.
    - **macOS and Linux:** every folder must be a real directory owned by you or root, not writable by group or others
      (sticky bit on root-owned `/tmp` is allowed).
    - **Windows:** folder ACLs must not grant other users modify, delete or take-ownership permissions, and folders must
      not be junctions or symlinks.
- **Version override checksum policy.** For non-pinned versions, Bevel checks `BEVEL_PAGEFIND_SHA256` / `Sha256` first,
  then the GitHub release `.sha256` file (with a warning that both files come from the same host), and otherwise fails
  with [[BEVEL113]]. `BEVEL_PAGEFIND_ALLOW_UNVERIFIED=1` bypasses verification and logs an error on every build.

See <xref:extensions/bevel-pagefind/binary> for cache configuration and CI setup.

## Related

- <xref:reference/internals>
- <xref:deploy/exporting>
- <xref:deploy/authorization>
- <xref:help/dev-tools>
- <xref:extensions/bevel-pagefind/binary>
