#!/usr/bin/env bash
# Packs Bevel, Bevel.Markdown, Bevel.SocialCards, Bevel.Images (and the templates) and proves it installs into a brand-new ASP.NET Core app from the produced .nupkg:
# add package -> build (prebuild generates typed data) -> static export -> run in Production.
#
# SKIP_PACK=1 reuses already-packed .nupkg files instead of wiping artifacts/ and repacking (same convention as eng/template-test.sh).
# PACKAGES_DIR (default: <repo>/artifacts) is the directory holding them; it must contain Bevel, Bevel.Markdown, Bevel.SocialCards, Bevel.Images and
# Bevel.Templates nupkgs that all share exactly one version. Nothing in PACKAGES_DIR is ever deleted in this mode. Without SKIP_PACK, behaviour is unchanged.
set -euo pipefail

# BEVEL_SMOKE_SDK=11.0.100 runs the whole smoke test under another SDK; BEVEL_SMOKE_TFM overrides the app's target framework.
SMOKE_TFM="${BEVEL_SMOKE_TFM:-net10.0}"
write_global_json() {
  if [[ -n "${BEVEL_SMOKE_SDK:-}" ]]; then
    printf '{ "sdk": { "version": "%s", "rollForward": "latestFeature", "allowPrerelease": true } }\n' "$BEVEL_SMOKE_SDK" > global.json
  else
    cp "$ROOT/global.json" global.json   # same SDK policy as the repo / CI
  fi
}

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
ARTIFACTS="$ROOT/artifacts"
if [[ -n "${SKIP_PACK:-}" ]]; then
  ARTIFACTS="$(cd "${PACKAGES_DIR:-$ROOT/artifacts}" 2>/dev/null && pwd)" || { echo "FAIL: PACKAGES_DIR '${PACKAGES_DIR:-$ROOT/artifacts}' does not exist"; exit 1; }
fi
# Resolve symlinks (macOS /var -> /private/var): the SDK 11 Razor generator derives component namespaces from relative paths and breaks on symlinked project dirs.
WORK="$(cd "$(mktemp -d)" && pwd -P)"
trap '[[ -z "${KEEP:-}" ]] && rm -rf "$WORK"; [[ -n "${APP_PID:-}" ]] && kill "$APP_PID" 2>/dev/null || true' EXIT

if [[ -z "${SKIP_PACK:-}" ]]; then
  echo "==> Packing Bevel"
  rm -rf "$ARTIFACTS"
  dotnet pack "$ROOT/src/Bevel" -c Release -o "$ARTIFACTS" --nologo -v q
  dotnet pack "$ROOT/src/Bevel.Markdown" -c Release -o "$ARTIFACTS" --nologo -v q
  dotnet pack "$ROOT/src/Bevel.SocialCards" -c Release -o "$ARTIFACTS" --nologo -v q
  dotnet pack "$ROOT/src/Bevel.Images" -c Release -o "$ARTIFACTS" --nologo -v q
  dotnet pack "$ROOT/src/Bevel.Templates" -c Release -o "$ARTIFACTS" --nologo -v q
else
  echo "==> Using prebuilt packages from $ARTIFACTS (SKIP_PACK)"
  smoke_fail() { echo "FAIL: $*"; exit 1; }
  shopt -s nullglob
  SMOKE_VERSIONS=()
  for id in Bevel Bevel.Markdown Bevel.SocialCards Bevel.Images Bevel.Templates; do
    pk=("$ARTIFACTS/$id".[0-9]*.nupkg)
    [[ ${#pk[@]} -eq 1 ]] || smoke_fail "expected exactly one $id nupkg in $ARTIFACTS, found ${#pk[@]}"
    v="$(basename "${pk[0]}" .nupkg)"; SMOKE_VERSIONS+=("${v#"$id".}")
  done
  [[ "$(printf '%s\n' "${SMOKE_VERSIONS[@]}" | sort -u | wc -l | tr -d ' ')" -eq 1 ]] || smoke_fail "package versions differ in $ARTIFACTS: ${SMOKE_VERSIONS[*]}"
  shopt -u nullglob
fi

# Make sure the freshly packed version is used, not a stale copy from the global packages cache.
GLOBAL="$(dotnet nuget locals global-packages --list | sed 's/^global-packages: //')"
rm -rf "${GLOBAL%/}/bevel" "${GLOBAL%/}/bevel.markdown" "${GLOBAL%/}/bevel.socialcards" "${GLOBAL%/}/bevel.images"

echo "==> Creating a fresh app in $WORK/app"
mkdir -p "$WORK/app" && cd "$WORK/app"
# Run outside the repo so the repo's global.json / Directory.Build.props do not apply.
write_global_json
dotnet new web -n SmokeApp -f "$SMOKE_TFM" -o . --no-restore >/dev/null
cat > nuget.config <<XML
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
    <add key="local" value="$ARTIFACTS" />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
  </packageSources>
  <packageSourceMapping>
    <packageSource key="local"><package pattern="Bevel" /><package pattern="Bevel.Markdown" /><package pattern="Bevel.SocialCards" /><package pattern="Bevel.Images" /></packageSource>
    <packageSource key="nuget.org"><package pattern="*" /></packageSource>
  </packageSourceMapping>
</configuration>
XML

dotnet add package Bevel --prerelease --no-restore >/dev/null
# Fall back to the already-cached packages if nuget.org is unreachable.
dotnet restore --nologo -v q || dotnet restore --nologo -v q --source "$ARTIFACTS" --source "$GLOBAL"

mkdir -p Data/Site Pages
cat > Data/Site/SiteInfo.cs <<'CS'
namespace SmokeApp.Data.Site;

[DataSource("Site", "./site.json")]
public sealed record SiteInfo(string Title);
CS
echo '{ "title": "Smoke Test Site" }' > Data/Site/site.json
# No using directives on purpose: IServiceCollection and IConfiguration come from the app's implicit global usings,
# which prebuild must honor when it compiles Data/**.
cat > Data/Site/SiteStartup.cs <<'CS'
namespace SmokeApp.Data.Site;

public sealed class SiteStartup : IBevelDataStartup
{
    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
    }
}
CS

cat > _Imports.razor <<'RZ'
@using Microsoft.AspNetCore.Components.Web
@using Bevel
RZ
cat > Pages/HomePage.razor <<'RZ'
@inject ISiteData Data
<html>
<head><title>@Data.Site.Title</title></head>
<body><h1>@Data.Site.Title</h1><p id="build">@(Data.Build.Git.ShortHash ?? Data.Build.Version)</p></body>
</html>
RZ
cat > Program.cs <<'CS'
using SmokeApp.Pages;

var builder = WebApplication.CreateBuilder(args);
builder.AddBevel();
var app = builder.Build();
app.MapStatic<HomePage>("/");
app.Run();
CS

# Data.Build: give the app a git history when git is available, so the export can be checked against the real short hash.
# Without git (or a repo) the build info has no hash and the page shows the project version instead.
EXPECTED_BUILD="1.0.0"
if command -v git >/dev/null 2>&1 \
   && git init -q . \
   && git add -A \
   && git -c user.name=smoke -c user.email=smoke@example.com -c commit.gpgsign=false commit -q -m smoke; then
  EXPECTED_BUILD="$(git rev-parse --short=7 HEAD)"
fi

echo "==> Building"
dotnet build -c Release --no-restore --nologo -v q

echo "==> Fast rebuilds: unchanged builds after a data run skip BevelPrebuild and CoreCompile"
for i in 1 2; do
  dotnet build -c Release --no-restore --nologo -v n > "$WORK/b-fast$i.log" 2>&1
  grep -q 'Skipping target "BevelPrebuild"' "$WORK/b-fast$i.log" \
    || { echo "FAIL: unchanged build #$i after a data run did not skip BevelPrebuild"; exit 1; }
  grep -q 'Skipping target "CoreCompile"' "$WORK/b-fast$i.log" \
    || { echo "FAIL: unchanged build #$i after a data run did not skip CoreCompile"; exit 1; }
done

echo "==> Incremental prebuild"
dotnet build -c Release --no-restore --nologo -v n | grep -q 'Skipping target "BevelPrebuild"' \
  || { echo "FAIL: unchanged second build did not skip BevelPrebuild"; exit 1; }
sleep 1.1; echo '{ "title": "Smoke Test Site" }' > Data/Site/site.json
dotnet build -c Release --no-restore --nologo -v n | grep -q 'Skipping target "BevelPrebuild"' \
  && { echo "FAIL: BevelPrebuild was skipped after a data file changed"; exit 1; }
dotnet build -c Release --no-restore --nologo -v q

echo "==> Incremental prebuild: tool identity change reruns the prebuild"
TOOLRSP=$(find obj -name bevel-tool.rsp | head -1)
[ -n "$TOOLRSP" ] || { echo "FAIL: bevel-tool.rsp not written"; exit 1; }
sleep 1.1; echo 'scheme=0|old-tool' > "$TOOLRSP"
dotnet build -c Release --no-restore --nologo -v n > "$WORK/b-tool.log"
grep -q 'Skipping target "BevelPrebuild"' "$WORK/b-tool.log" \
  && { echo "FAIL: BevelPrebuild skipped after tool identity changed"; exit 1; }
dotnet build -c Release --no-restore --nologo -v q

echo "==> Incremental prebuild: recursive wildcard outside Data/"
mkdir -p content/seed
cat > Data/Site/Note.cs <<'CS'
namespace SmokeApp.Data.Site;

[DataSource("Notes", "../../content/**/*.json")]
public sealed record Note(string Title);
CS
echo '{ "title": "Seed" }' > content/seed/seed.json
dotnet build -c Release --no-restore --nologo -v q
dotnet build -c Release --no-restore --nologo -v n | grep -q 'Skipping target "BevelPrebuild"' \
  || { echo "FAIL: build with a wildcard source outside Data/ did not settle"; exit 1; }
sleep 1.1; mkdir -p content/new/nested && echo '{ "title": "Added" }' > content/new/nested/added.json
dotnet build -c Release --no-restore --nologo -v n > "$WORK/b-add.log"
grep -q 'Skipping target "BevelPrebuild"' "$WORK/b-add.log" \
  && { echo "FAIL: BevelPrebuild skipped after a file was added in a new nested folder"; exit 1; }
grep -rq "Added" obj --include="Bevel.Data.*.json" \
  || { echo "FAIL: added nested file missing from generated data"; exit 1; }
sleep 1.1; rm -rf content/new
dotnet build -c Release --no-restore --nologo -v n > "$WORK/b-del.log"
grep -q 'Skipping target "BevelPrebuild"' "$WORK/b-del.log" \
  && { echo "FAIL: BevelPrebuild skipped after a nested folder was deleted"; exit 1; }
if grep -rq "Added" obj --include="Bevel.Data.*.json"; then echo "FAIL: deleted file still in generated data"; exit 1; fi
rm -f Data/Site/Note.cs; rm -rf content
dotnet build -c Release --no-restore --nologo -v q

echo "==> Static export"
dotnet run -c Release --no-build -- --bevel-build
grep -q "Smoke Test Site" wwwroot/index.html || { echo "FAIL: wwwroot/index.html missing site title"; exit 1; }
grep -q "<p id=\"build\">$EXPECTED_BUILD</p>" wwwroot/index.html \
  || { echo "FAIL: wwwroot/index.html missing Data.Build value '$EXPECTED_BUILD'"; grep -o '<p id="build">[^<]*' wwwroot/index.html || true; exit 1; }

echo "==> Running in Production"
PORT=5187
ASPNETCORE_ENVIRONMENT=Production ASPNETCORE_URLS="http://127.0.0.1:$PORT" dotnet run -c Release --no-build --no-launch-profile >"$WORK/run.log" 2>&1 &
APP_PID=$!
for _ in $(seq 1 30); do
  if curl -fsS "http://127.0.0.1:$PORT/" -o "$WORK/home.html" 2>/dev/null; then break; fi
  sleep 1
done
grep -q "Smoke Test Site" "$WORK/home.html" || { echo "FAIL: GET / missing site title"; cat "$WORK/run.log"; exit 1; }

kill "$APP_PID" 2>/dev/null || true; APP_PID=""

# Publish export: BevelExportOnPublish must export into the PUBLISH wwwroot, never the project's.
echo "==> Publish export (app with datasets)"
rm -rf wwwroot   # drop the earlier `--bevel-build` output so we can prove publish does not recreate it
dotnet publish -c Release --no-restore -o "$WORK/pub" -p:BevelExportOnPublish=true --nologo -v q
grep -q "Smoke Test Site" "$WORK/pub/wwwroot/index.html" || { echo "FAIL: publish/wwwroot/index.html missing site title"; exit 1; }
[[ ! -e wwwroot/index.html ]] || { echo "FAIL: publish exported into the project's wwwroot"; exit 1; }

echo "==> Publish export (app without Data/ or bevel.json)"
mkdir -p "$WORK/nodata" && cd "$WORK/nodata"
write_global_json
cp ../app/nuget.config nuget.config
dotnet new web -n NoDataApp -f "$SMOKE_TFM" -o . --no-restore >/dev/null
dotnet add package Bevel --prerelease --no-restore >/dev/null
dotnet restore --nologo -v q || dotnet restore --nologo -v q --source "$ARTIFACTS" --source "$GLOBAL"
mkdir -p Pages
printf '@using Microsoft.AspNetCore.Components.Web\n@using Bevel\n' > _Imports.razor
cat > Pages/PlainPage.razor <<'RZ'
<html><head><title>Plain</title></head><body><h1>No Data Here</h1></body></html>
RZ
cat > Program.cs <<'CS'
using NoDataApp.Pages;

var builder = WebApplication.CreateBuilder(args);
builder.AddBevel();
var app = builder.Build();
app.MapStatic<PlainPage>("/");
app.Run();
CS
dotnet publish -c Release --no-restore -o "$WORK/pub2" -p:BevelExportOnPublish=true --nologo -v q
grep -q "No Data Here" "$WORK/pub2/wwwroot/index.html" || { echo "FAIL: no-data publish did not export"; exit 1; }
[[ ! -e wwwroot/index.html ]] || { echo "FAIL: no-data publish exported into the project's wwwroot"; exit 1; }

echo "==> Bevel.Markdown (processors at build time, components at render time)"
mkdir -p "$WORK/md" && cd "$WORK/md"
write_global_json
cp ../app/nuget.config nuget.config
dotnet new web -n MdApp -f "$SMOKE_TFM" -o . --no-restore >/dev/null
dotnet add package Bevel --prerelease --no-restore >/dev/null
dotnet add package Bevel.Markdown --prerelease --no-restore >/dev/null
dotnet restore --nologo -v q || dotnet restore --nologo -v q --source "$ARTIFACTS" --source "$GLOBAL"
mkdir -p Data/Posts Pages
cat > Data/Posts/Post.cs <<'CS'
using Bevel.Markdown;

namespace MdApp.Data.Posts;

[DataSource("Posts", "./*.md")]
public sealed record Post(
    string Slug,
    string Title,
    string RawMarkdown,
    [Process<WordCountProcessor>(nameof(RawMarkdown))] int WordCount,
    [Process<HeadingsProcessor>(nameof(RawMarkdown))] IReadOnlyList<MarkdownHeading> Headings,
    [Process<ExcerptProcessor>(nameof(RawMarkdown))] string Excerpt);
CS
cat > Data/Posts/hello.md <<'MD'
---
slug: hello
title: Hello Markdown
---
EXCERPT-SMOKE-TEXT before the marker.

<!--more-->

## Second Heading

![diagram](pic.png)
MD
cat > Data/SiteMarkdown.cs <<'CS'
using Bevel.Markdown;

namespace MdApp.Data;

// One shared setup, called from DataStartup (build time: processors) and Program.cs (render time: components).
public static class SiteMarkdown
{
    public static IServiceCollection AddSiteMarkdown(this IServiceCollection services)
        => services.AddBevelMarkdown();
}
CS
cat > Data/DataStartup.cs <<'CS'
namespace MdApp.Data;

public sealed class DataStartup : IBevelDataStartup
{
    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddSiteMarkdown();
    }
}
CS
cat > _Imports.razor <<'RZ'
@using Microsoft.AspNetCore.Components.Web
@using Bevel
@using Bevel.Markdown
@using MdApp.Data.Posts
RZ
cat > Pages/PostPage.razor <<'RZ'
@inject IBevelMarkdown Md
@{ var r = Md.Render(Post.RawMarkdown, "/posts/hello/"); }
<html>
<head><title>@Post.Title</title></head>
<body>
<p class="excerpt">@Post.Excerpt</p>
<p class="wc">wc=@Post.WordCount headings=@Post.Headings.Count</p>
<TableOfContents Rendered="r" />
<MarkdownContent Content="@Post.RawMarkdown" AssetBase="/posts/hello/" />
</body>
</html>
@code {
    [Parameter] public Post Post { get; set; } = default!;
}
RZ
cat > Program.cs <<'CS'
using MdApp;
using MdApp.Data;
using MdApp.Pages;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSiteMarkdown();
builder.AddBevel();
var app = builder.Build();
app.MapStatic<PostPage>("/posts/{Slug}", (ISiteData data) => data.Posts);
app.Run();
CS
dotnet build -c Release --no-restore --nologo -v q
dotnet run -c Release --no-build -- --bevel-build
PAGE=$(find wwwroot -path '*posts*' -name '*.html' | head -1)
[[ -n "$PAGE" ]] || { echo "FAIL: markdown post page not exported"; exit 1; }
grep -q 'id="second-heading"' "$PAGE" || { echo "FAIL: heading id missing"; exit 1; }
grep -q 'href="#second-heading"' "$PAGE" || { echo "FAIL: TableOfContents link missing"; exit 1; }
grep -q '/posts/hello/pic.png' "$PAGE" || { echo "FAIL: image URL not rewritten with AssetBase"; exit 1; }
grep -q 'EXCERPT-SMOKE-TEXT' "$PAGE" || { echo "FAIL: excerpt text missing"; exit 1; }
grep -q 'wc=' "$PAGE" || { echo "FAIL: word count missing"; exit 1; }

echo "==> Bevel.Markdown: missing build-time registration fails with BEVELMD001"
cp Data/DataStartup.cs "$WORK/DataStartup.cs.bak"
sed -i.tmp '/AddSiteMarkdown/d' Data/DataStartup.cs && rm -f Data/DataStartup.cs.tmp
if dotnet build -c Release --no-restore --nologo -v q > "$WORK/md-neg.log" 2>&1; then
  echo "FAIL: build succeeded without Bevel.Markdown registration"; cat "$WORK/md-neg.log"; exit 1
fi
grep -q BEVELMD001 "$WORK/md-neg.log" || { echo "FAIL: BEVELMD001 not reported"; cat "$WORK/md-neg.log"; exit 1; }
cp "$WORK/DataStartup.cs.bak" Data/DataStartup.cs
dotnet build -c Release --no-restore --nologo -v q


echo "==> Bevel.Images (BevelImage and Markdown images: WebP variants next to the source, manifest-owned, warm cache on re-export)"
mkdir -p "$WORK/img" && cd "$WORK/img"
write_global_json
cp ../app/nuget.config nuget.config
dotnet new web -n ImgApp -f "$SMOKE_TFM" -o . --no-restore >/dev/null
dotnet add package Bevel --prerelease --no-restore >/dev/null
dotnet add package Bevel.Images --prerelease --no-restore >/dev/null
dotnet add package Bevel.Markdown --prerelease --no-restore >/dev/null
dotnet restore --nologo -v q || dotnet restore --nologo -v q --source "$ARTIFACTS" --source "$GLOBAL"
mkdir -p Pages wwwroot/img Content/a
cp "$ROOT/tests/Fixtures/Images/baseline.jpg" wwwroot/img/hero.jpg   # 640x480: gets the 480w variant (and 640w), never upscaled
cp "$ROOT/tests/Fixtures/Images/baseline.jpg" Content/a/hero.jpg      # asset-folder image next to "content": served at /posts/a/hero.jpg
printf '@using Microsoft.AspNetCore.Components.Web\n@using Bevel\n@using Bevel.Images\n@using Bevel.Markdown\n' > _Imports.razor
cat > Pages/ImagePage.razor <<'RZ'
<html><head><title>Images</title></head>
<body><BevelImage Src="/img/hero.jpg" Alt="Hero" /></body></html>
RZ
cat > Pages/MarkdownImagePage.razor <<'RZ'
<html><head><title>Markdown images</title></head>
<body><MarkdownContent Content="@Source" AssetBase="/posts/a/" /></body></html>
@code {
    // Asset-folder image (relative URL + AssetBase), a wwwroot image, an external one (must pass through) and a missing one (BEVEL131 warning, plain <img>).
    private const string Source = """
        ![Asset hero](hero.jpg)

        ![Site hero](/img/hero.jpg)

        ![External](https://example.com/ext.png)

        ![Missing](missing.jpg)
        """;
}
RZ
cat > Pages/RenderedImagePage.razor <<'RZ'
@inject IBevelMarkdown Md
@{ var rendered = Md.Render("# Rendered\n\n## Section\n\n![Asset hero](hero.jpg)\n", "/posts/a/"); }
<html><head><title>Rendered markdown images</title></head>
<body><TableOfContents Rendered="rendered" /><MarkdownContent Rendered="rendered" /></body></html>
RZ
cat > Program.cs <<'CS'
using Bevel.Images;
using Bevel.Markdown;
using ImgApp.Pages;

var builder = WebApplication.CreateBuilder(args);
builder.AddBevel(o => o.AssetFolders.Add(new("Content", "/posts", "*.jpg")));
builder.Services.AddBevelMarkdown();
builder.Services.AddBevelImages();
var app = builder.Build();
app.MapStatic<ImagePage>("/");
app.MapStatic<MarkdownImagePage>("/md");
app.MapStatic<RenderedImagePage>("/rendered");
app.Run();
CS
dotnet build -c Release --no-restore --nologo -v q
check_markdown_images() {  # check_markdown_images <run log>
  local page; page=$(find wwwroot -maxdepth 2 \( -name 'md.html' -o -path 'wwwroot/md/index.html' \) | head -1)
  [[ -n "$page" ]] || { echo "FAIL: Markdown image page not exported"; find wwwroot | head -30; exit 1; }
  [[ "$(grep -o '<picture>' "$page" | wc -l | tr -d ' ')" == 2 ]] \
    || { echo "FAIL: expected exactly 2 <picture> (asset-folder and wwwroot image) in $page"; cat "$page"; exit 1; }
  grep -q 'src="/posts/a/hero\.jpg"' "$page" || { echo "FAIL: asset-folder image src missing"; exit 1; }
  grep -q '<img src="https://example.com/ext\.png"' "$page" || { echo "FAIL: external image is not a plain <img> with its URL unchanged"; exit 1; }
  ! grep -q 'ext\.png[^>]*\.webp\|<picture>[^<]*<source[^>]*ext\.png' "$page" || { echo "FAIL: external image got variants"; exit 1; }
  grep -q 'src="/posts/a/missing\.jpg"' "$page" && ! grep -q 'missing\..*\.webp' "$page" \
    || { echo "FAIL: missing image is not a plain <img>"; exit 1; }
  grep -q 'BEVEL131' "$1" || { echo "FAIL: no BEVEL131 warning for the missing Markdown image"; exit 1; }
  local n=0 url
  while IFS= read -r url; do
    [[ -f "wwwroot${url}" ]] || { echo "FAIL: Markdown srcset URL $url does not exist in the output"; exit 1; }
    grep -q "${url#/}" wwwroot/.bevel-output.json || { echo "FAIL: $url is not listed in .bevel-output.json"; exit 1; }
    n=$((n+1))
  done < <(grep -o 'srcset="[^"]*"' "$page" | sed 's/^srcset="//; s/"$//' | tr ',' '\n' | awk '{print $1}')
  [[ "$n" -ge 2 ]] || { echo "FAIL: Markdown pictures have fewer than 2 srcset URLs"; exit 1; }
  # Documented pattern: Md.Render(...) shared with <MarkdownContent Rendered="...">.
  local rp; rp=$(find wwwroot -maxdepth 2 \( -name 'rendered.html' -o -path 'wwwroot/rendered/index.html' \) | head -1)
  [[ -n "$rp" ]] || { echo "FAIL: Rendered-pattern page not exported"; exit 1; }
  grep -q '<picture>' "$rp" || { echo "FAIL: <MarkdownContent Rendered=...> produced no <picture>"; cat "$rp"; exit 1; }
  local rn=0
  while IFS= read -r url; do
    [[ -f "wwwroot${url}" ]] || { echo "FAIL: Rendered-pattern srcset URL $url does not exist in the output"; exit 1; }
    rn=$((rn+1))
  done < <(grep -o 'srcset="[^"]*"' "$rp" | sed 's/^srcset="//; s/"$//' | tr ',' '\n' | awk '{print $1}')
  [[ "$rn" -ge 1 ]] || { echo "FAIL: Rendered-pattern picture has no srcset URLs"; exit 1; }
  find wwwroot/posts/a -name 'hero.*w.*.webp' | grep -q . || { echo "FAIL: no variants next to the asset-folder image"; exit 1; }
}

dotnet run -c Release --no-build -- --bevel-build 2>&1 | tee "$WORK/img-run1.log"
# Match the stable part of the summary line only: "Bevel.Images: N variants exported (H cache hits, E encodes this process)".
SUMMARY1=$(grep -o 'Bevel\.Images: [0-9]* variants exported ([0-9]* cache hits, [0-9]* encodes this process)' "$WORK/img-run1.log" || true)
[[ -n "$SUMMARY1" ]] || { echo "FAIL: first export logged no Bevel.Images summary line"; exit 1; }
echo "    first export:  $SUMMARY1"
ENC1=$(sed -E 's/.*, ([0-9]+) encodes this process.*/\1/' <<<"$SUMMARY1")
[[ "$ENC1" -gt 0 ]] || { echo "FAIL: first export (cold cache) performed no encodes: $SUMMARY1"; exit 1; }
VARIANTS=$(find wwwroot/img -name 'hero.*w.*.webp')
[[ -n "$VARIANTS" ]] || { echo "FAIL: no hero.<width>w.<hash>.webp next to the source in wwwroot/img"; find wwwroot; exit 1; }
for v in $VARIANTS; do
  [[ "$(head -c 4 "$v")" == "RIFF" && "$(head -c 12 "$v" | tail -c 4)" == "WEBP" ]] || { echo "FAIL: $v is not a WebP file"; exit 1; }
  [[ "$(wc -c < "$v")" -lt "$(wc -c < wwwroot/img/hero.jpg)" ]] || { echo "FAIL: $v is not smaller than the original"; exit 1; }
  grep -q "img/$(basename "$v")" wwwroot/.bevel-output.json || { echo "FAIL: $(basename "$v") is not listed in .bevel-output.json"; cat wwwroot/.bevel-output.json; exit 1; }
done
grep -q '<picture>' wwwroot/index.html || { echo "FAIL: exported HTML has no <picture>"; exit 1; }
SRCSET=$(grep -o 'srcset="[^"]*"' wwwroot/index.html | head -1 | sed 's/^srcset="//; s/"$//')
[[ -n "$SRCSET" ]] || { echo "FAIL: <picture> has no srcset"; exit 1; }
while IFS= read -r url; do
  [[ -f "wwwroot${url}" ]] || { echo "FAIL: srcset URL $url does not exist in the output"; exit 1; }
done < <(tr ',' '\n' <<<"$SRCSET" | awk '{print $1}')
check_markdown_images "$WORK/img-run1.log"
echo "==> Bevel.Images: second export succeeds with no encodes"
dotnet run -c Release --no-build -- --bevel-build 2>&1 | tee "$WORK/img-run2.log"
SUMMARY2=$(grep -o 'Bevel\.Images: [0-9]* variants exported ([0-9]* cache hits, [0-9]* encodes this process)' "$WORK/img-run2.log" || true)
[[ -n "$SUMMARY2" ]] || { echo "FAIL: second export failed or logged no Bevel.Images summary line"; exit 1; }
echo "    second export: $SUMMARY2"
grep -q ', 0 encodes this process)' <<<"$SUMMARY2" || { echo "FAIL: second export performed encodes: $SUMMARY2"; exit 1; }
find wwwroot/img -name 'hero.*w.*.webp' | grep -q . || { echo "FAIL: variants missing after the second export"; exit 1; }
grep -q 'img/hero\.' wwwroot/.bevel-output.json || { echo "FAIL: manifest lost the variants after the second export"; exit 1; }
check_markdown_images "$WORK/img-run2.log"

echo "==> dotnet new bevel-socialcard (item template into a bevel project with Bevel.SocialCards)"
SC_PKG=$(ls "$ARTIFACTS"/Bevel.Templates.*.nupkg | head -1)
HIVE="$WORK/hive"
dotnet new install "$SC_PKG" --debug:custom-hive "$HIVE" >/dev/null
mkdir -p "$WORK/sc" && cd "$WORK/sc"
write_global_json
cp ../app/nuget.config nuget.config
dotnet new web -n ScApp -f "$SMOKE_TFM" -o . --no-restore >/dev/null
dotnet add package Bevel --prerelease --no-restore >/dev/null
dotnet add package Bevel.SocialCards --prerelease --no-restore >/dev/null
# -n is required: without it the CLI names the file after the current folder.
dotnet new bevel-socialcard -n SocialCard --debug:custom-hive "$HIVE" >/dev/null
[[ -f Components/SocialCard.razor && -f wwwroot/cards/social-card.css && -f social-card-README.md ]] \
  || { echo "FAIL: bevel-socialcard did not generate its files"; exit 1; }
# Single source: the css is copied from the package at pack time; the razor body must equal the package default.
cmp -s wwwroot/cards/social-card.css "$ROOT/src/Bevel.SocialCards/Components/social-card.css" \
  || { echo "FAIL: template social-card.css differs from the package source"; exit 1; }
diff <(sed -n '/^@{/,$p' Components/SocialCard.razor) <(sed -n '/^@{/,$p' "$ROOT/src/Bevel.SocialCards/Components/DefaultSocialCard.razor") >/dev/null \
  || { echo "FAIL: template SocialCard.razor markup drifted from the package default"; exit 1; }
printf '@using Microsoft.AspNetCore.Components.Web\n' > _Imports.razor
cat > Program.cs <<'CS'
using Bevel;
using Bevel.SocialCards;
using ScApp.Components;   // the user's SocialCard; unambiguous next to Bevel.SocialCards (package default is DefaultSocialCard)

var builder = WebApplication.CreateBuilder(args);
builder.AddBevel();
builder.Services.AddBevelSocialCards(o =>
{
    o.UseTemplate<SocialCard>();   // the user's copy, proving it resolves and derives SocialCardComponent
    o.Stylesheets.Add("cards/social-card.css");
});
var app = builder.Build();
app.MapSocialCard("/cards/home.png", _ => new SocialCardData { Title = "Smoke card", Description = "Rendered by the smoke test" });
app.MapSocialCards<Item>("/cards/{Slug}.png", () => new[] { new Item("one", "First card"), new Item("two", "Second card") },
    i => new SocialCardData { Title = i.Title });
app.Run();

record Item(string Slug, string Title);
CS
dotnet restore --nologo -v q || dotnet restore --nologo -v q --source "$ARTIFACTS" --source "$GLOBAL"
dotnet build -c Release --no-restore --nologo -v q
echo "==> Social cards: static export renders PNGs"
dotnet run -c Release --no-build -- --bevel-build
for f in wwwroot/cards/home.png wwwroot/cards/one.png wwwroot/cards/two.png; do
  [[ -f "$f" ]] || { echo "FAIL: $f not exported"; find wwwroot | head -30; exit 1; }
  [[ "$(head -c 8 "$f" | xxd -p)" == "89504e470d0a1a0a" ]] || { echo "FAIL: $f is not a PNG"; exit 1; }
  [[ "$(wc -c < "$f")" -gt 2000 ]] || { echo "FAIL: $f is suspiciously small"; exit 1; }
done

echo "==> dotnet new bevel-socialcard --style (editable copy of a package style)"
cp "$WORK/sc/wwwroot/cards/home.png" "$WORK/home-minimal-light.png"
style_case() {  # style_case <style> <image|css>
  local style="$1" kind="$2"
  mkdir -p "$WORK/sc-$style" && cd "$WORK/sc-$style"
  write_global_json
  cp ../app/nuget.config nuget.config
  dotnet new web -n ScApp -f "$SMOKE_TFM" -o . --no-restore >/dev/null
  dotnet add package Bevel --prerelease --no-restore >/dev/null
  dotnet add package Bevel.SocialCards --prerelease --no-restore >/dev/null
  dotnet new bevel-socialcard -n SocialCard --style "$style" --debug:custom-hive "$HIVE" >/dev/null
  [[ -f wwwroot/cards/style.css && -f wwwroot/cards/social-card-safe-area.svg && -f wwwroot/cards/social-card-safe-area.png ]] \
    || { echo "FAIL: --style $style did not copy style.css and the safe-area overlay"; exit 1; }
  grep -q "'$style'" wwwroot/cards/style.css || { echo "FAIL: style.css is not the $style copy"; exit 1; }
  ! grep -q '/_card/bevel/styles' wwwroot/cards/style.css || { echo "FAIL: copied style.css still points at the packaged background"; exit 1; }
  ! grep -rq BEVEL_STYLE_NAME . || { echo "FAIL: BEVEL_STYLE_NAME left in generated files"; exit 1; }
  grep -q "\*\*$style\*\*" social-card-README.md || { echo "FAIL: README does not name the $style style"; exit 1; }
  [[ ! -d wwwroot/cards/_styles ]] || { echo "FAIL: staging folder leaked into the generated project"; exit 1; }
  if [[ "$kind" == image ]]; then
    [[ -f wwwroot/cards/background.png && -f wwwroot/cards/background@2x.png ]] || { echo "FAIL: --style $style did not copy its background"; exit 1; }
    cmp -s wwwroot/cards/background.png "$ROOT/src/Bevel.SocialCards/Assets/styles/$style/background.png" \
      || { echo "FAIL: copied background.png differs from the package's"; exit 1; }
  else
    [[ ! -e wwwroot/cards/background.png ]] || { echo "FAIL: css-only style $style copied a background"; exit 1; }
  fi
  printf '@using Microsoft.AspNetCore.Components.Web\n' > _Imports.razor
  cat > Program.cs <<CS
using Bevel;
using Bevel.SocialCards;
using ScApp.Components;

var builder = WebApplication.CreateBuilder(args);
builder.AddBevel();
builder.Services.AddBevelSocialCards(o =>
{
    o.UseTemplate<SocialCard>();
    o.Stylesheets.Add("cards/social-card.css");
    o.Stylesheets.Add("cards/style.css");
});
var app = builder.Build();
app.MapSocialCard("/cards/home.png", _ => new SocialCardData { Title = "Smoke card", Description = "Rendered by the smoke test" });
app.Run();
CS
  dotnet restore --nologo -v q || dotnet restore --nologo -v q --source "$ARTIFACTS" --source "$GLOBAL"
  dotnet build -c Release --no-restore --nologo -v q
  dotnet run -c Release --no-build -- --bevel-build
  local f=wwwroot/cards/home.png
  [[ -f "$f" && "$(head -c 8 "$f" | xxd -p)" == "89504e470d0a1a0a" ]] || { echo "FAIL: $style card is not a PNG"; exit 1; }
  # The style (and for image styles the copied background) must actually be applied: the card differs from the minimal-light render.
  ! cmp -s "$f" "$WORK/home-minimal-light.png" || { echo "FAIL: $style card is identical to the minimal-light card (style not applied)"; exit 1; }
  cp "$f" "$WORK/home-$style.png"
  if [[ "$kind" == image ]]; then
    # Swapping the copied background must change the card: proves the user's copy (not the package preset) is what renders.
    cp "$ROOT/src/Bevel.SocialCards/Assets/styles/mesh/background.png" wwwroot/cards/background.png
    [[ "$style" != mesh ]] || cp "$ROOT/src/Bevel.SocialCards/Assets/styles/bevel/background.png" wwwroot/cards/background.png
    rm -f wwwroot/cards/home.png
    dotnet build -c Release --no-restore --nologo -v q
    dotnet run -c Release --no-build -- --bevel-build
    ! cmp -s wwwroot/cards/home.png "$WORK/home-$style.png" || { echo "FAIL: editing cards/background.png did not change the $style card"; exit 1; }
  fi
}
style_case bevel image
style_case gradient css

echo "==> dotnet new bevel-blog --social-cards (cards generated, og:image in the exported head)"
mkdir -p "$WORK/blog" && cd "$WORK/blog"
write_global_json
cp ../app/nuget.config nuget.config
dotnet new bevel-blog -n BlogApp -o . --social-cards --debug:custom-hive "$HIVE" >/dev/null
grep -q 'Bevel.SocialCards' BlogApp.csproj || { echo "FAIL: --social-cards did not add the package reference"; exit 1; }
! grep -rq 'socialCards' --include='*.cs' --include='*.razor' --include='*.csproj' . || { echo "FAIL: template conditional left in generated files"; exit 1; }
dotnet restore --nologo -v q || dotnet restore --nologo -v q --source "$ARTIFACTS" --source "$GLOBAL"
dotnet build -c Release --no-restore --nologo -v q
dotnet run -c Release --no-build -- --bevel-build
for f in wwwroot/cards/home.png wwwroot/cards/hello-world.png; do
  [[ -f "$f" && "$(head -c 8 "$f" | xxd -p)" == "89504e470d0a1a0a" && "$(wc -c < "$f")" -gt 2000 ]] || { echo "FAIL: blog card $f missing or not a PNG"; exit 1; }
done
grep -q 'property="og:image" content="https://example.com/cards/hello-world.png"' wwwroot/posts/hello-world/index.html \
  || { echo "FAIL: post head missing og:image"; exit 1; }
grep -q 'property="og:image" content="https://example.com/cards/home.png"' wwwroot/index.html \
  || { echo "FAIL: home head missing og:image"; exit 1; }

echo "==> dotnet new bevel-blog (default: no social cards)"
mkdir -p "$WORK/blog0" && cd "$WORK/blog0"
write_global_json
cp ../app/nuget.config nuget.config
dotnet new bevel-blog -n BlogApp -o . --debug:custom-hive "$HIVE" >/dev/null
! grep -rq 'SocialCard' --include='*.cs' --include='*.razor' --include='*.csproj' . || { echo "FAIL: default bevel-blog references social cards"; exit 1; }

echo "==> Smoke test passed"
