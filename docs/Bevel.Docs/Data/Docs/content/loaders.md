---
title: Loaders and build-time services
description: Load data that does not come from a file with IBevelDataLoader, register build-time services, and track input files.
order: 14
since: "0.1"
label: Advanced
labelTone: ink
---

Use an `IBevelDataLoader<T>` when a dataset comes from an API, a database, or a combination of other datasets rather than a single file. The loader runs during `dotnet build` and exposes a property on `ISiteData` like any `[DataSource]`.

```csharp title="Data/PostCountLoader.cs"
[DependsOn("Posts")]
public sealed class PostCountLoader : IBevelDataLoader<int>
{
    public string Name => "PostCount";

    public Task<int> LoadAsync(
        BevelLoadContext context,
        CancellationToken cancellationToken = default)
        => Task.FromResult(
            context.Get<IReadOnlyList<BlogPost>>("Posts").Count);
}
```

If your data does live in a file using a format Bevel does not read yet, write a format reader instead (<xref:content/custom-formats>).

## Build-time vs runtime isolation

> [!IMPORTANT]
> The prebuild compiles `Data/**/*.cs` on its own — separately from `Pages/`, `Components/`, and `Program.cs`. Types declared outside `Data/` are not visible inside loaders, processors, or groupers.

Put any shared DI registrations in a single extension method under `Data/`:

```csharp title="Data/SiteServices.cs" nocompile
public static class SiteServices
{
    public static IServiceCollection AddSiteServices(
        this IServiceCollection services,
        IConfiguration config)
    {
        services.Configure<SiteOptions>(config.GetSection("Site"));
        services.AddSingleton<IClock, SystemClock>();
        return services;
    }
}
```

Call it from `IBevelDataStartup` for build-time code and from `Program.cs` for the running site:

```csharp title="Data/DataStartup.cs" nocompile
public sealed class DataStartup : IBevelDataStartup
{
    public void ConfigureServices(
        IServiceCollection services,
        IConfiguration configuration)
        => services.AddSiteServices(configuration);
}
```

```csharp title="Program.cs" nocompile
builder.Services.AddSiteServices(builder.Configuration);
```

- Processors, groupers, and format readers share this same build-time service container.
- Built-in services: `IConfiguration`, `IHostEnvironment`, `BevelLoadContext`, and `ILogger<T>`.
- Each loader runs in its own DI scope.
- Configuration follows `WebApplication.CreateBuilder` (<xref:content/build-environment>).

> [!WARNING]
> CI builds must reach any database or API your loaders call. Never return secrets from a loader — output is compiled into generated C# code and embedded in your assembly.

<Screenshot Src="/img/content/build-vs-runtime-di-light.png" Dark="/img/content/build-vs-runtime-di-dark.png" Alt="Comparison diagram of the prebuild DI host configured in IBevelDataStartup versus the runtime ASP.NET Core DI host configured in Program.cs, highlighting which services each host can access." Caption="Data loaders and plugins run in the prebuild host, separate from Program.cs." />

## Build-time services

The prebuild uses your project's global usings, `LangVersion`, `Nullable`, and `DefineConstants`, and loads NuGet packages referenced by `Data/**/*.cs` in an isolated load context.

## Tell Bevel which files a loader reads

The prebuild skips itself when no tracked input changes:

| Source | How to track it |
| --- | --- |
| `context.ReadJsonAsync` / `ReadYamlAsync` / `ReadMarkdownAsync` / `ReadXmlAsync` | Tracked automatically. |
| Files read with `File.Read*` | Call `context.RegisterInputFile(path)`. |
| Directory listings | Call `RegisterInputDirectory(path)` or `RegisterRecursiveInputDirectory(path)`. |
| HTTP APIs or databases | Set `<BevelPrebuildAlwaysRun>true</BevelPrebuildAlwaysRun>` (<xref:MSBuild.BevelPrebuildAlwaysRun>). |

Avoid clock checks such as `DateTime.Now` inside loaders: the data is frozen at build time and stays stale until the next prebuild runs.

```csharp title="Data/CountriesLoader.cs"
public sealed class CountriesLoader
    : IBevelDataLoader<IReadOnlyList<string>>
{
    public string Name => "Countries";

    public Task<IReadOnlyList<string>> LoadAsync(
        BevelLoadContext context,
        CancellationToken cancellationToken = default)
    {
        var path = context.ResolvePath(
            "Data/Countries/countries.txt");
        context.RegisterInputFile(path);
        return Task.FromResult<IReadOnlyList<string>>(
            File.ReadAllLines(path));
    }
}
```

## Force a rebuild

While developing, run `dotnet watch` so edits under `Data/` and registered input files reload automatically in Development. To force a one-off rebuild from the terminal:

```bash title="Terminal"
dotnet build --no-incremental
```

## Example: an HTTP API loader

This loader fetches releases from a JSON endpoint during the build and exposes them as `Data.Releases`:

```csharp title="Data/Releases/ApiReleasesLoader.cs"
using System.Net.Http.Json;

public sealed record ApiRelease(
    string TagName,
    DateTimeOffset PublishedAt);

public sealed class ApiReleasesLoader(HttpClient http)
    : IBevelDataLoader<IReadOnlyList<ApiRelease>>
{
    public string Name => "Releases";

    public async Task<IReadOnlyList<ApiRelease>> LoadAsync(
        BevelLoadContext context,
        CancellationToken cancellationToken = default)
    {
        var url = "https://api.example.com/releases";
        var releases = await http
            .GetFromJsonAsync<List<ApiRelease>>(
                url, cancellationToken);
        return releases ?? [];
    }
}
```

Register `services.AddSingleton<HttpClient>();` in `DataStartup.ConfigureServices`, and set `<BevelPrebuildAlwaysRun>true</BevelPrebuildAlwaysRun>` in your `.csproj` so every build checks for new releases.

## Related

- <xref:content/processors>
- <xref:content/groups>
- <xref:content/build-environment>
- <xref:content/custom-formats>
