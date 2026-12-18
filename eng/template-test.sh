#!/usr/bin/env bash
# Packs Bevel, Bevel.Markdown, Bevel.Feeds, Bevel.Csv, Bevel.Toml, Bevel.Git, Bevel.Formats, Bevel.SocialCards, Bevel.Pagefind, Bevel.StructuredData, Bevel.Images, Bevel.Minify, Bevel.Editor and Bevel.Templates, installs the template pack into an ISOLATED template hive (the user's global
# `dotnet new` installs are never touched), and for every template/option combination runs
# new -> restore -> build -> `dotnet run -- --bevel-build`, then checks the exported files and the template .gitignore.
# SKIP_PACK=1 reuses already-packed nupkgs instead of wiping artifacts/ and repacking; nothing in the directory is ever deleted.
# PACKAGES_DIR (default: <repo>/artifacts) is the directory holding them (only with SKIP_PACK); it must contain exactly one nupkg for each of the
# 12 packages, all sharing one version. Without SKIP_PACK, behaviour is unchanged.
set -euo pipefail

TFM="${BEVEL_SMOKE_TFM:-net10.0}"   # templates target net10.0; kept for symmetry with smoke-test.sh
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
ARTIFACTS="$ROOT/artifacts"
if [[ -n "${SKIP_PACK:-}" ]]; then
  ARTIFACTS="$(cd "${PACKAGES_DIR:-$ROOT/artifacts}" 2>/dev/null && pwd)" || { echo "FAIL: PACKAGES_DIR '${PACKAGES_DIR:-$ROOT/artifacts}' does not exist"; exit 1; }
fi
# Resolve symlinks (macOS /var -> /private/var): the Razor generator breaks on symlinked project dirs.
WORK="$(cd "$(mktemp -d)" && pwd -P)"
HIVE="$WORK/hive"
trap '[[ -z "${KEEP:-}" ]] && rm -rf "$WORK"' EXIT

write_global_json() {
  if [[ -n "${BEVEL_SMOKE_SDK:-}" ]]; then
    printf '{ "sdk": { "version": "%s", "rollForward": "latestFeature", "allowPrerelease": true } }\n' "$BEVEL_SMOKE_SDK" > global.json
  else
    cp "$ROOT/global.json" global.json
  fi
}
fail() { echo "FAIL: $*"; exit 1; }

if [[ -z "${SKIP_PACK:-}" ]]; then
  echo "==> Packing Bevel and Bevel.Templates"
  rm -rf "$ARTIFACTS"
  dotnet pack "$ROOT/src/Bevel" -c Release -o "$ARTIFACTS" --nologo -v q
  dotnet pack "$ROOT/src/Bevel.Markdown" -c Release -o "$ARTIFACTS" --nologo -v q
  dotnet pack "$ROOT/src/Bevel.Feeds" -c Release -o "$ARTIFACTS" --nologo -v q
  dotnet pack "$ROOT/src/Bevel.Csv" -c Release -o "$ARTIFACTS" --nologo -v q
  dotnet pack "$ROOT/src/Bevel.Toml" -c Release -o "$ARTIFACTS" --nologo -v q
  dotnet pack "$ROOT/src/Bevel.Git" -c Release -o "$ARTIFACTS" --nologo -v q
  dotnet pack "$ROOT/src/Bevel.Formats" -c Release -o "$ARTIFACTS" --nologo -v q
  dotnet pack "$ROOT/src/Bevel.SocialCards" -c Release -o "$ARTIFACTS" --nologo -v q
  dotnet pack "$ROOT/src/Bevel.Pagefind" -c Release -o "$ARTIFACTS" --nologo -v q
  dotnet pack "$ROOT/src/Bevel.StructuredData" -c Release -o "$ARTIFACTS" --nologo -v q
  dotnet pack "$ROOT/src/Bevel.Images" -c Release -o "$ARTIFACTS" --nologo -v q
  dotnet pack "$ROOT/src/Bevel.Minify" -c Release -o "$ARTIFACTS" --nologo -v q
  dotnet pack "$ROOT/src/Bevel.Editor" -c Release -o "$ARTIFACTS" --nologo -v q
  dotnet pack "$ROOT/src/Bevel.Templates" -c Release -o "$ARTIFACTS" --nologo -v q
fi

shopt -s nullglob
if [[ -n "${SKIP_PACK:-}" ]]; then
  PK_VERSIONS=()
  for id in Bevel Bevel.Markdown Bevel.Feeds Bevel.Csv Bevel.Toml Bevel.Git Bevel.Formats Bevel.SocialCards Bevel.Pagefind Bevel.StructuredData Bevel.Images Bevel.Minify Bevel.Editor Bevel.Templates; do
    pk=("$ARTIFACTS/$id".[0-9]*.nupkg)
    [[ ${#pk[@]} -eq 1 ]] || fail "expected exactly one $id nupkg in $ARTIFACTS, found ${#pk[@]}"
    v="$(basename "${pk[0]}" .nupkg)"; PK_VERSIONS+=("${v#"$id".}")
  done
  [[ "$(printf '%s\n' "${PK_VERSIONS[@]}" | sort -u | wc -l | tr -d ' ')" -eq 1 ]] || fail "package versions differ in $ARTIFACTS: ${PK_VERSIONS[*]}"
fi
TPKGS=("$ARTIFACTS"/Bevel.Templates.*.nupkg)
[[ ${#TPKGS[@]} -eq 1 ]] || fail "expected exactly one Bevel.Templates nupkg in $ARTIFACTS, found ${#TPKGS[@]}"
TPKG="${TPKGS[0]}"
VER="$(basename "$TPKG" .nupkg)"; VER="${VER#Bevel.Templates.}"
[[ -f "$ARTIFACTS/Bevel.$VER.nupkg" ]] || fail "Bevel.$VER.nupkg missing: Bevel and Bevel.Templates versions differ"
[[ -f "$ARTIFACTS/Bevel.Markdown.$VER.nupkg" ]] || fail "Bevel.Markdown.$VER.nupkg missing: Bevel.Markdown version differs"
for p in Feeds Csv Toml Git Formats SocialCards Pagefind StructuredData Images Minify Editor; do
  [[ -f "$ARTIFACTS/Bevel.$p.$VER.nupkg" ]] || fail "Bevel.$p.$VER.nupkg missing: Bevel.$p version differs"
done
echo "==> Version $VER"
shopt -u nullglob

# Make sure freshly packed versions are used, not stale copies from the global packages cache.
GLOBAL="$(dotnet nuget locals global-packages --list | sed 's/^global-packages: //')"
rm -rf "${GLOBAL%/}/bevel" "${GLOBAL%/}/bevel.markdown" "${GLOBAL%/}/bevel.feeds" "${GLOBAL%/}/bevel.socialcards" "${GLOBAL%/}/bevel.csv" "${GLOBAL%/}/bevel.toml" "${GLOBAL%/}/bevel.git" "${GLOBAL%/}/bevel.formats" "${GLOBAL%/}/bevel.pagefind" "${GLOBAL%/}/bevel.structureddata" "${GLOBAL%/}/bevel.images" "${GLOBAL%/}/bevel.templates"

echo "==> Installing Bevel.Templates into isolated hive"
dotnet new install "$TPKG" --debug:custom-hive "$HIVE" >/dev/null

run_case() {  # run_case <dir-name> <template> <new-args...>
  local name="$1" template="$2"; shift 2
  local dir="$WORK/$name"
  echo "==> [$name] dotnet new $template $*"
  mkdir -p "$dir" && cd "$dir"
  write_global_json
  cat > nuget.config <<XML
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
    <add key="local" value="$ARTIFACTS" />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
  </packageSources>
  <packageSourceMapping>
    <packageSource key="local"><package pattern="Bevel" /><package pattern="Bevel.Markdown" /><package pattern="Bevel.Feeds" /><package pattern="Bevel.SocialCards" /></packageSource>
    <packageSource key="nuget.org"><package pattern="*" /></packageSource>
  </packageSourceMapping>
</configuration>
XML
  dotnet new "$template" -n "Foo$name" -o . --debug:custom-hive "$HIVE" "$@" >/dev/null
  [[ -f "Foo$name.csproj" ]] || fail "[$name] Foo$name.csproj not generated"
  grep -q "Include=\"Bevel\" VersionOverride=\"$VER\"" "Foo$name.csproj" || fail "[$name] csproj does not pin Bevel $VER"
  ! grep -rq BEVEL_PACKAGE_VERSION . || fail "[$name] BEVEL_PACKAGE_VERSION left in generated files"
  ! grep -rq BEVEL_BASE_PATH . || fail "[$name] BEVEL_BASE_PATH left in generated files"
  dotnet restore --nologo -v q || dotnet restore --nologo -v q --source "$ARTIFACTS" --source "$GLOBAL"
  dotnet build -c Release --no-restore --nologo -v q
  dotnet run -c Release --no-build -- --bevel-build

  # .gitignore: exported output is ignored, hand-written assets are tracked. add/status only, no commit.
  git init -q && git add -A
  local status; status="$(git status --porcelain)"
  if grep -E '(\.html|\.xml)$' <<<"$status" | grep -q .; then echo "$status"; fail "[$name] exported files are not git-ignored"; fi
  grep -q 'wwwroot/css/site.css' <<<"$status" || fail "[$name] wwwroot/css/site.css is not tracked"
  grep -Eq '(^|/)(bin|obj)/' <<<"$status" && fail "[$name] bin/obj not git-ignored"
  [[ -z "$(git ls-files --others --exclude-standard | grep -E '\.bevel-output\.json$' || true)" ]] || fail "[$name] .bevel-output.json not ignored"
  return 0
}

has()    { [[ -f "wwwroot/$1" ]] || fail "missing wwwroot/$1"; }
hasnot() { [[ ! -e "wwwroot/$1" ]] || fail "unexpected wwwroot/$1"; }
contains() { grep -q -- "$2" "wwwroot/$1" || fail "wwwroot/$1 does not contain: $2"; }

# --- bevel: default
run_case min bevel
has index.html; contains index.html "My Bevel Site"; contains index.html 'href="/css/site.css"'

# --- bevel: title with spaces + base path
run_case minbase bevel --site-title "Hello World" --base-path /repo
has index.html; contains index.html "Hello World"; contains index.html 'href="/repo/css/site.css"'

# --- bevel-blog: default (Release export, so drafts are removed)
run_case blog bevel-blog
has index.html; contains index.html "My Bevel Blog"; contains index.html "Hello, World"
has posts/hello-world/index.html
has posts/folder-post/index.html
has posts/folder-post/diagram.svg
contains posts/folder-post/index.html 'src="/posts/folder-post/diagram.svg"'
has about/index.html
has 404.html
has rss.xml; contains rss.xml "<link>https://example.com/</link>"; contains rss.xml "Hello, World"; contains rss.xml "https://example.com/posts/hello-world"
contains rss.xml 'rel="self"'; contains rss.xml "<pubDate>"; contains rss.xml 'isPermaLink="true"'
has sitemap.xml; contains sitemap.xml "https://example.com/about"
! grep -q "rss.xml" wwwroot/sitemap.xml || fail "feed listed in the sitemap"
hasnot posts/draft-post/index.html
! grep -q "Unpublished Draft" wwwroot/rss.xml wwwroot/index.html wwwroot/sitemap.xml || fail "draft leaked into the export"
hasnot posts/welcome/index.html
# Release export (run_case uses -c Release) must not publish the draft: no page, no RSS item, no sitemap entry.
! grep -rq "draft-post" wwwroot/rss.xml wwwroot/sitemap.xml wwwroot/index.html || fail "draft referenced in rss/sitemap/index of a Release export"

# --- bevel-blog: no sample content + custom title
run_case blognosample bevel-blog --no-sample-content --site-title "X"
has index.html; contains index.html ">X<"; has posts/welcome/index.html; contains rss.xml "Welcome"
hasnot posts/hello-world/index.html
hasnot posts/folder-post/index.html
[[ ! -e Data/Posts/folder-post ]] || fail "sample folder post was generated with --no-sample-content"
[[ ! -e Data/Posts/draft-post.md ]] || fail "sample draft was generated with --no-sample-content"

# --- bevel-blog: base path
run_case blogbase bevel-blog --base-path /repo
has index.html; contains index.html 'href="/repo/css/site.css"'
contains rss.xml "<link>https://example.com/repo/</link>"
contains rss.xml "https://example.com/repo/posts/hello-world"
contains rss.xml 'href="https://example.com/repo/rss.xml"'
! grep -q 'repo/repo' wwwroot/rss.xml wwwroot/sitemap.xml || fail "path base doubled in rss/sitemap"
contains sitemap.xml "https://example.com/repo/about"
contains posts/folder-post/index.html 'src="/repo/posts/folder-post/diagram.svg"'

# --- bevel-blog --social-cards: Bevel.SocialCards restores from the freshly packed local feed
run_case blogcards bevel-blog --social-cards
has index.html; has cards/home.png; has cards/hello-world.png
for f in wwwroot/cards/*.png; do
  [[ "$(head -c 8 "$f" | xxd -p)" == "89504e470d0a1a0a" ]] || fail "$f is not a PNG"
done
grep -q "Include=\"Bevel.SocialCards\" VersionOverride=\"$VER\"" Fooblogcards.csproj || fail "csproj does not pin Bevel.SocialCards $VER"
contains index.html 'property="og:image"'; contains index.html '/cards/home.png'
contains posts/hello-world/index.html 'og:image'; contains posts/hello-world/index.html '/cards/hello-world.png'
hasnot posts/draft-post/index.html
! ls wwwroot/cards | grep -q draft || fail "draft post got a social card in a Release export"

# --- bevel + bevel-socialcard item template, once per --style kind (image style: bevel; css-only style: gradient)
card_case() {  # card_case <name> <style> <image|css>   (cwd becomes the app dir)
  local name="$1" style="$2" kind="$3" ns="Foo$1"
  local styles="$ROOT/src/Bevel.SocialCards/Assets/styles/$style"
  run_case "$name" bevel
  dotnet add "$ns.csproj" package Bevel.SocialCards --version "$VER" --no-restore >/dev/null
  dotnet new bevel-socialcard -n SocialCard --style "$style" --debug:custom-hive "$HIVE" >/dev/null
  [[ -f Components/SocialCard.razor && -f wwwroot/cards/style.css ]] || fail "[$name] bevel-socialcard did not generate its files"
  [[ -f wwwroot/cards/social-card-safe-area.svg && -f wwwroot/cards/social-card-safe-area.png ]] || fail "[$name] --style $style did not copy the safe-area overlay"
  grep -q "'$style'" wwwroot/cards/style.css || fail "[$name] style.css is not the $style copy"
  ! grep -q '/_card/bevel/styles' wwwroot/cards/style.css || fail "[$name] copied style.css still points at the packaged background"
  ! grep -rq BEVEL_STYLE_NAME . || fail "[$name] BEVEL_STYLE_NAME left in generated files"
  grep -q "\*\*$style\*\*" social-card-README.md || fail "[$name] README does not name the $style style"
  [[ ! -d wwwroot/cards/_styles ]] || fail "[$name] staging folder leaked into the generated project"
  if [[ "$kind" == image ]]; then
    [[ -f wwwroot/cards/background.png && -f wwwroot/cards/background@2x.png ]] || fail "[$name] --style $style did not copy its background"
    cmp -s wwwroot/cards/background.png "$styles/background.png" || fail "[$name] background.png differs from the package's"
    cmp -s wwwroot/cards/background@2x.png "$ROOT/design/social-cards/backgrounds/$style@2x.png" || fail "[$name] background@2x.png differs from the package's"
  else
    [[ ! -e wwwroot/cards/background.png && ! -e wwwroot/cards/background@2x.png ]] || fail "[$name] css-only style $style copied a background"
  fi
  python3 - "$ns" <<'PY'
import sys
ns = sys.argv[1]
p = "Program.cs"
t = open(p).read()
t = "using Bevel.SocialCards;\nusing " + ns + ".Components;\n" + t
t = t.replace("var app = builder.Build();", """builder.Services.AddBevelSocialCards(o =>
{
    o.UseTemplate<SocialCard>();
    o.Stylesheets.Add("cards/social-card.css");
    o.Stylesheets.Add("cards/style.css");
});
var app = builder.Build();""")
t = t.replace("app.Run();", """app.MapSocialCard("/cards/home.png", _ => new SocialCardData { Title = "Template card", Description = "From the local feed" });
app.Run();""")
open(p, "w").write(t)
PY
  dotnet restore --nologo -v q
  dotnet build -c Release --no-restore --nologo -v q
  dotnet run -c Release --no-build -- --bevel-build
  [[ "$(head -c 8 wwwroot/cards/home.png | xxd -p)" == "89504e470d0a1a0a" ]] || fail "[$name] $style card is not a PNG"
  cp wwwroot/cards/home.png "$WORK/card-$style.png"
}
card_case card bevel image
card_case cardcss gradient css
! cmp -s "$WORK/card-bevel.png" "$WORK/card-gradient.png" || fail "gradient card is identical to the bevel card (style not applied)"

cd "$WORK"
echo "==> Uninstalling templates from the isolated hive"
dotnet new uninstall Bevel.Templates --debug:custom-hive "$HIVE" >/dev/null

echo "==> Template test passed"
