#!/usr/bin/env bash
# Packs Strop and proves it installs into a brand-new ASP.NET Core app from the produced .nupkg:
# add package -> build (prebuild generates typed data) -> static export -> run in Production.
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
ARTIFACTS="$ROOT/artifacts"
WORK="$(mktemp -d)"
trap '[[ -z "${KEEP:-}" ]] && rm -rf "$WORK"; [[ -n "${APP_PID:-}" ]] && kill "$APP_PID" 2>/dev/null || true' EXIT

echo "==> Packing Strop"
rm -rf "$ARTIFACTS"
dotnet pack "$ROOT/src/Strop" -c Release -o "$ARTIFACTS" --nologo -v q

# Make sure the freshly packed version is used, not a stale copy from the global packages cache.
GLOBAL="$(dotnet nuget locals global-packages --list | sed 's/^global-packages: //')"
rm -rf "${GLOBAL%/}/strop"

echo "==> Creating a fresh app in $WORK/app"
mkdir -p "$WORK/app" && cd "$WORK/app"
# Run outside the repo so the repo's global.json / Directory.Build.props do not apply.
cp "$ROOT/global.json" global.json   # same SDK policy as the repo / CI
dotnet new web -n SmokeApp -f net10.0 -o . --no-restore >/dev/null
cat > nuget.config <<XML
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
    <add key="local" value="$ARTIFACTS" />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
  </packageSources>
  <packageSourceMapping>
    <packageSource key="local"><package pattern="Strop" /></packageSource>
    <packageSource key="nuget.org"><package pattern="*" /></packageSource>
  </packageSourceMapping>
</configuration>
XML

dotnet add package Strop --prerelease --no-restore >/dev/null
# Fall back to the already-cached packages if nuget.org is unreachable.
dotnet restore --nologo -v q || dotnet restore --nologo -v q --source "$ARTIFACTS" --source "$GLOBAL"

mkdir -p Data/Site Pages
cat > Data/Site/SiteInfo.cs <<'CS'
namespace SmokeApp.Data.Site;

[StropDataSource("Site", "./site.json")]
public sealed record SiteInfo(string Title);
CS
echo '{ "title": "Smoke Test Site" }' > Data/Site/site.json
# No using directives on purpose: IServiceCollection and IConfiguration come from the app's implicit global usings,
# which prebuild must honour when it compiles Data/**.
cat > Data/Site/SiteStartup.cs <<'CS'
namespace SmokeApp.Data.Site;

public sealed class SiteStartup : IStropDataStartup
{
    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
    }
}
CS

cat > _Imports.razor <<'RZ'
@using Microsoft.AspNetCore.Components.Web
@using Strop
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
builder.AddStrop();
var app = builder.Build();
app.MapStatic<HomePage>("/");
app.Run();
CS

echo "==> Building"
dotnet build -c Release --no-restore --nologo -v q

echo "==> Static export"
dotnet run -c Release --no-build -- --strop-build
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

# Publish export: StropExportOnPublish must export into the PUBLISH wwwroot, never the project's.
echo "==> Publish export (app with datasets)"
rm -rf wwwroot   # drop the earlier `--strop-build` output so we can prove publish does not recreate it
dotnet publish -c Release --no-restore -o "$WORK/pub" -p:StropExportOnPublish=true --nologo -v q
grep -q "Smoke Test Site" "$WORK/pub/wwwroot/index.html" || { echo "FAIL: publish/wwwroot/index.html missing site title"; exit 1; }
[[ ! -e wwwroot/index.html ]] || { echo "FAIL: publish exported into the project's wwwroot"; exit 1; }

echo "==> Publish export (app without Data/ or strop.json)"
mkdir -p "$WORK/nodata" && cd "$WORK/nodata"
cp "$ROOT/global.json" global.json
cp ../app/nuget.config nuget.config
dotnet new web -n NoDataApp -f net10.0 -o . --no-restore >/dev/null
dotnet add package Strop --prerelease --no-restore >/dev/null
dotnet restore --nologo -v q || dotnet restore --nologo -v q --source "$ARTIFACTS" --source "$GLOBAL"
mkdir -p Pages
printf '@using Microsoft.AspNetCore.Components.Web\n@using Strop\n' > _Imports.razor
cat > Pages/PlainPage.razor <<'RZ'
<html><head><title>Plain</title></head><body><h1>No Data Here</h1></body></html>
RZ
cat > Program.cs <<'CS'
using NoDataApp.Pages;

var builder = WebApplication.CreateBuilder(args);
builder.AddStrop();
var app = builder.Build();
app.MapStatic<PlainPage>("/");
app.Run();
CS
dotnet publish -c Release --no-restore -o "$WORK/pub2" -p:StropExportOnPublish=true --nologo -v q
grep -q "No Data Here" "$WORK/pub2/wwwroot/index.html" || { echo "FAIL: no-data publish did not export"; exit 1; }
[[ ! -e wwwroot/index.html ]] || { echo "FAIL: no-data publish exported into the project's wwwroot"; exit 1; }

echo "==> Smoke test passed"
