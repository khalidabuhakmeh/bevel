---
title: Security and trust boundaries
description: Export trust boundaries, scoped symlink rules, dev tools loopback and DNS-rebinding defenses, and Pagefind binary verification.
order: 7
label: Advanced
labelTone: ink
---

Review this page when you configure CI exports, mount asset folders, enable remote dev tools, or override `Bevel.Pagefind` versions. Each section states what Bevel enforces and what you need to keep safe.

```bash title="Terminal"
# Safe CI export: non-root user, explicit output folder, Release
dotnet run -c Release --no-launch-profile -- --bevel-build dist
```

<Screenshot Src="/img/reference/security-boundaries-light.png" Dark="/img/reference/security-boundaries-dark.png" Alt="Boundary diagram showing path traversal, escaping symlinks, root --bevel-out paths, and script breakout in JSON-LD blocked, alongside opt-in raw HTML removal via AllowRawHtml = false." Caption="Bevel blocks traversal paths, outside symlinks, and unsafe export targets; raw HTML removal is opt-in." />

## Export trust boundary

Before writing any file, Bevel validates planned paths and resolves the physical location of the output directory (following links and reparse points). It refuses to write to:

- Filesystem roots or your home directory
- The content root, its ancestors, or ancestors of `wwwroot`
- Symbolic links, or paths resolving through links into protected roots
- Any directory containing `*.csproj`, `*.sln`, `*.slnx`, or `.git`

Bevel repeats the physical-location check before creating the directory, after acquiring `.bevel-output.lock`, before writing the journal, and before committing. Because .NET file APIs are path-based rather than handle-relative, **export only into a directory tree no untrusted user or process can write to**, and run exports as a non-elevated user.

## Symlink policy

Bevel scopes symlink rules by boundary instead of banning legitimate OS links (such as macOS `/tmp` → `/private/tmp`):

| Boundary | Symlinks allowed? | What you should ensure |
| --- | --- | --- |
| `AssetFolders` | Source folder yes; links **below** it never followed | Keep published assets inside the configured folder. |
| Static export (`--bevel-build`) | Output folder itself **never** a link | Export into a private, non-shared directory tree. |
| Image cache (`obj/bevel-images`) | Treated as trusted build output | If redirected, keep the target writable only by you. |
| Pagefind cache | **No** non-root symlinks anywhere up to root | Use a user-owned directory (`0700` on Unix). |

## Dev tools security model

Dev tools read build and route metadata, so Bevel applies layered defenses:

- **Development only.** Never registered or served outside `Development` or during exports. Exported HTML is byte-for-byte identical.
- **Loopback only by default.** Non-loopback requests return a bare `404`.
- **Host allowlist (DNS-rebinding defense).** Loopback requests must carry `Host` matching `localhost`, `127.0.0.1`, `[::1]`, or `*.localhost`. See [OWASP DNS Rebinding](https://wstg.owasp.org/latest/15-Client-side/19-DNS_Rebinding/).
- **Required header and no CORS.** `/_bevel/api/v1` requires `X-Bevel-DevTools: 1` and rejects CORS preflights (`OPTIONS`).
- **Read-only and allowlisted.** Only `GET` and `HEAD` are accepted. Panels return sanitized fields without env vars, config values, connection strings, absolute paths, emails, or site content.
- **Local DOM reads and strict headers.** Head/OG previews stay in your browser DOM inside a closed shadow root. Responses send `Cache-Control: no-store`, `X-Content-Type-Options: nosniff`, `Referrer-Policy: no-referrer`, frame protection, and a strict CSP on `/_bevel`. Failing panels are isolated and log [[BEVEL129]].
- **Live-reload SSE (`/_bevel/live`).** Strictly loopback- and `Host`-gated like `/_bevel`, emits only reload/asset event names and diagnostic summaries (never file contents), caps concurrent clients, and is never registered outside `Development` or during `--bevel-build`.

To lock down or enable container access, configure `options.DevTools` (see <xref:help/dev-tools#reach-dev-tools-from-a-container>):

```csharp title="Program.cs" nocompile
builder.AddBevel(o =>
{
    o.DevTools.AllowRemote = true;
    o.DevTools.AllowedHosts.Add("dev.internal");
});
```

## Pagefind binary verification

`Bevel.Pagefind` verifies both the downloaded archive and every directory in the cache path before executing the binary:

- **Pinned release hashes.** Downloads use an isolated HTTPS client restricted to GitHub release hosts (`github.com`, `release-assets.githubusercontent.com`, `objects.githubusercontent.com`) and verify against the pinned SHA-256.
- **Cache path safety.** Fails closed with [[BEVEL111]] if the cache folder or any parent up to root is writable by others or is a non-root symlink/reparse point (sticky bit on root-owned `/tmp` is allowed on Unix).
- **Version override checksums.** Non-pinned versions check `BEVEL_PAGEFIND_SHA256` / `Sha256` first, then the release `.sha256` file (with a warning), else fail with [[BEVEL113]]:

```bash title="Terminal"
export BEVEL_PAGEFIND_SHA256="<expected-sha256-hex>"
dotnet run -c Release -- --bevel-build dist
```

Setting `BEVEL_PAGEFIND_ALLOW_UNVERIFIED=1` bypasses checksum verification and logs an error on every build. See <xref:extensions/bevel-pagefind/binary> for cache configuration and CI setup.

## Related

- <xref:reference/internals>
- <xref:deploy/exporting>
- <xref:deploy/authorization>
- <xref:help/dev-tools>
- <xref:extensions/bevel-pagefind/binary>
