# Vendored: MicroLighter

- Version: **2.2.0** (MIT, see `LICENSE`)
- Upstream: https://github.com/davatron5000/microlighter (tag `v2.2.0`)
- Source of these files: the published npm tarball, fetched with plain `curl` (no npm run):
  `https://registry.npmjs.org/microlighter/-/microlighter-2.2.0.tgz`
- Tarball SHA256: `c0974a6b971ecfade1949ba75eba5aed12b43df1358c0fe72ed370f2dc39e942`
- Copied from the tarball: `LICENSE`, `README.md`, `dist/*.js` (not the `.d.ts`), `dist/themes/*.css`, `dist/grammars/*.js`.

## Usage
Load as an ES module and call `highlightAll({ languageAliases })`. Needs the CSS Custom Highlight API; without it the code stays plain text.
The vendored default alias table already contains everything below, so passing it is optional:

```js
import { highlightAll } from "/vendor/microlighter/index.js";
highlightAll({ languageAliases: { cs: "csharp", razor: "razor", cshtml: "razor", xml: "xml",
  csproj: "xml", msbuild: "xml", props: "xml", targets: "xml", slnx: "xml",
  yml: "yaml", sh: "bash", shell: "bash" } });
```
Upstream already maps `sh`/`shell`/`zsh`→`bash`, `yml`→`yaml`, `js`/`jsx`→`javascript`, `ts`→`typescript`, `py`, `rb`, `md`, `docker`, `gql`, `sass`. There is no `shell`, `razor` or `xml` grammar upstream.

## Local patches
1. **Alias defaults** (`grammar-dependencies.js`, `microlighter.js`, `micro-lighter-element.js` and both `.min.js`, marked `BEVEL-PATCH` in the unminified files): added to the built-in `languageAliases` table:
   `cs→csharp, razor→razor, cshtml→razor, xml→xml, csproj/msbuild/props/targets/slnx→xml`.
   Why: the loader infers dependency modules from scope names (`source.cs` → module `cs`), but the module is `csharp`; every inferred name goes through this table, so `cs→csharp` fixes it. The same table makes the user-facing aliases work for the auto-runner and the custom element, which accept no options.
   The `.min.js` files were patched with `sed` on the minified source (prefix of the `const e={docker:…}` table); they are not rebuilt from source.
2. **New grammars** (not upstream), dropped into `grammars/` so the loader's `import("./grammars/<name>.js")` finds them:
   - `grammars/razor.js`: purpose-built Razor/Blazor grammar (`scopeName: text.aspnetcorerazor`, `dependencies: ["csharp","html"]`). Derived from dotnet/vscode-csharp `aspnetcorerazor.tmLanguage.yml` (MIT).
   - `grammars/xml.js`: port of VS Code `text.xml` (MIT), `source.java` embeds removed.
   Notices are in `/THIRD-PARTY-NOTICES.md`.

Manual fixture: `../../js/grammar-tests.html`.
