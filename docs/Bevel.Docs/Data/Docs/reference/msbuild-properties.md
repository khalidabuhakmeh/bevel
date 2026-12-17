---
title: MSBuild properties
description: Every Bevel MSBuild property you can set in your project file, with defaults.
order: 5
---

Use these when a default does not fit your build, for example, to export on `dotnet publish`. Set them in the project
file, as below.

```xml title="MySite.csproj"
<PropertyGroup>
    <BevelExportOnPublish>true</BevelExportOnPublish>
</PropertyGroup>
```

Set them in your `.csproj`, in a `Directory.Build.props` file, or on the command line with `-p:Name=value`:

```xml title="MySite.csproj"
<Project Sdk="Microsoft.NET.Sdk.Web">

    <PropertyGroup>
        <TargetFramework>net10.0</TargetFramework>
        <!-- Export the site when you run dotnet publish -->
        <BevelExportOnPublish>true</BevelExportOnPublish>
        <!-- Re-run the prebuild on every build -->
        <BevelPrebuildAlwaysRun>true</BevelPrebuildAlwaysRun>
    </PropertyGroup>

</Project>
```

The command line form:

```bash title="Terminal"
dotnet publish -c Release -p:BevelExportOnPublish=true
```

They control the prebuild and the publish export. For settings you write in C#, see <xref:reference/options>. For build
problems, see <xref:reference/diagnostics>.

<OptionsTable For="MSBuild" />

> [!NOTE]
> **Why it works this way.** The prebuild runs inside `dotnet build`, before your project compiles. That is why these
> are MSBuild properties and not C# options. Your code does not exist yet when the step runs.

## Related

- <xref:reference/cli-and-environment>
