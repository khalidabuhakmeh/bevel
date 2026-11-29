#!/usr/bin/env bash
# Packs Bevel and proves it installs into a brand-new ASP.NET Core app from the produced .nupkg:
# add package -> build (prebuild generates typed data) -> static export -> run in Production.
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
# Resolve symlinks (macOS /var -> /private/var): the SDK 11 Razor generator derives component namespaces from relative paths and breaks on symlinked project dirs.
WORK="$(cd "$(mktemp -d)" && pwd -P)"
trap '[[ -z "${KEEP:-}" ]] && rm -rf "$WORK"; [[ -n "${APP_PID:-}" ]] && kill "$APP_PID" 2>/dev/null || true' EXIT

echo "==> Packing Bevel"
rm -rf "$ARTIFACTS"
dotnet pack "$ROOT/src/Bevel" -c Release -o "$ARTIFACTS" --nologo -v q

# Make sure the freshly packed version is used, not a stale copy from the global packages cache.
GLOBAL="$(dotnet nuget locals global-packages --list | sed 's/^global-packages: //')"
rm -rf "${GLOBAL%/}/bevel"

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
    <packageSource key="local"><package pattern="Bevel" /></packageSource>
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
# which prebuild must honour when it compiles Data/**.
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
<body><h1>@Data.Site.Title</h1></body>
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

echo "==> Smoke test passed"
