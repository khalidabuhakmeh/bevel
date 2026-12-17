---
title: CLI and environment
description: The --bevel-build flag, environment variables, build environment and exit codes that control exports and the prebuild.
order: 4
---

The export is a flag on your own app, not a separate tool. These are the flags, variables and exit codes, starting with
the commands you will use most.

```bash title="Terminal"
# export to the default folder
dotnet run -c Release -- --bevel-build
dotnet run -c Release -- --bevel-build dist       # export to ./dist
# same, from the environment
BEVEL_BUILD=true dotnet run -c Release
```

You export a Bevel site by running your own app in export mode. Bevel renders every static route, writes the files, then
stops. It binds no ports.

## Command-line flags

| Flag                                           | Meaning                                                        |
|------------------------------------------------|----------------------------------------------------------------|
| `--bevel-build`                                | Turn on export mode.                                           |
| `--bevel-build <dir>` or `--bevel-build=<dir>` | Export mode, writing to `<dir>`.                               |
| `--bevel-out <dir>` or `--bevel-out=<dir>`     | Set the output folder. Does not turn on export mode by itself. |

Flags are case-insensitive. A relative `<dir>` resolves against the content root.

## Environment variables

| Variable                                       | Meaning                                                                                                             |
|------------------------------------------------|---------------------------------------------------------------------------------------------------------------------|
| `BEVEL_BUILD`                                  | `true` or `1` turns on export mode when no flag is given.                                                           |
| `BEVEL_OUT`                                    | Output folder for `BEVEL_BUILD`.                                                                                    |
| `ASPNETCORE_ENVIRONMENT`, `DOTNET_ENVIRONMENT` | Build environment for the prebuild, ahead of `BevelEnvironment`. Also decides live or exported serving at run time. |
| `DOTNET_gcServer`                              | Set to `0` to cut peak memory during an export.                                                                     |
| `DOTNET_GCHeapHardLimit`                       | Cap the heap, such as `0x40000000` for 1 GB.                                                                        |

Common invocations:

```bash title="Terminal"
# export to ./wwwroot
dotnet run -c Release -- --bevel-build
# export to a folder
dotnet run -c Release -- --bevel-build artifacts/site
# the same, from the environment (CI)
BEVEL_BUILD=1 BEVEL_OUT=artifacts/site \
    dotnet run -c Release --no-launch-profile
```

Configuration key `Bevel:RepoRoot` overrides how Bevel finds the repo root for `@/` paths in processors. Set it in
`appsettings.json`:

```json title="appsettings.json"
{
    "Bevel": {
        "RepoRoot": "../.."
    }
}
```

## Which output folder wins

Bevel picks the first of these that is set:

1. `BevelOptions.ExportOutputPath`
2. The folder from `--bevel-build <dir>`, `--bevel-out` or `BEVEL_OUT`
3. `BevelOptions.OutputPath`
4. `wwwroot`

`BevelOptions.ExportOnStart` forces export mode on or off, whatever the flags say.

Bevel refuses unsafe folders: a filesystem root, your home directory, the content root or its ancestors, a symbolic
link, or any folder holding a `.csproj`, `.sln`, `.slnx` or `.git` entry. `--bevel-build .` fails without touching
anything.

## Build environment

The prebuild runs as `Development` in a Debug build and `Production` in a Release build. Bevel resolves it from, in
order, `ASPNETCORE_ENVIRONMENT`, `DOTNET_ENVIRONMENT`, then <xref:MSBuild.BevelEnvironment>. Changing it reruns the
prebuild.

> [!WARNING]
> Exporting data built for `Development` logs a warning. A processor that keeps drafts in `Development` will publish
> them. Export with `-c Release`.

## Publish export

Set <xref:MSBuild.BevelExportOnPublish> and `dotnet publish` runs the export for you. Bevel starts the export child
process with `DOTNET_gcServer=0` unless you already set it. It writes to <xref:MSBuild.BevelOutputPath>, which defaults
to `$(PublishDir)wwwroot`.

## Exit codes

| Code | When                                                                |
|------|---------------------------------------------------------------------|
| `0`  | The export finished, including every `AfterExport` step.            |
| `1`  | A page failed, an output path was refused, or an export step threw. |

The files are already written when an export step fails. Cancellation of an export step passes through as it is.

## Related

- <xref:reference/options>
- <xref:reference/msbuild-properties>
- <xref:reference/templates>
