---
title: Build environment
description: See which environment name build-time code runs under, and how to build production data from a Debug build.
order: 11
since: "0.1"
---

Use `ASPNETCORE_ENVIRONMENT` to control which environment processors, loaders, and `appsettings.{Environment}.json` run under during `dotnet build`.

```bash title="Terminal"
ASPNETCORE_ENVIRONMENT=Production dotnet build
```

Bevel picks the first value that is set:

1. `ASPNETCORE_ENVIRONMENT`
2. `DOTNET_ENVIRONMENT`
3. The `BevelEnvironment` MSBuild property (`Development` for Debug builds, `Production` otherwise)

## Common commands

| Command | Environment | User secrets | Export warning? |
| --- | --- | --- | --- |
| `dotnet build` (Debug) | `Development` | Loaded | Yes, if exported |
| `dotnet run -c Release -- --bevel-build` | `Production` | Skipped | No |
| `ASPNETCORE_ENVIRONMENT=Staging dotnet build` | `Staging` | Skipped | No |

Bevel treats the resolved environment name as a build input. Changing it reruns the prebuild automatically:

```bash title="Terminal"
ASPNETCORE_ENVIRONMENT=Staging dotnet build
```

## Export Production data

If you export data that was built for `Development`, Bevel logs a warning because drafts or dev-only items may be included. Always build and export with `-c Release` for publishing:

```bash title="Terminal"
dotnet run -c Release -- --bevel-build
```

## Read configuration at build time

Configuration follows `WebApplication.CreateBuilder` order: `appsettings.json`, `appsettings.{Environment}.json`, user secrets (`Development` only), then environment variables. Inject `IConfiguration` into any loader or processor to read environment-specific values:

```json title="appsettings.Production.json"
{
  "Site": { "IncludeDrafts": false }
}
```

## Related

- <xref:content/drafts>
- <xref:content/loaders>
- <xref:MSBuild.BevelPrebuildEnabled>
