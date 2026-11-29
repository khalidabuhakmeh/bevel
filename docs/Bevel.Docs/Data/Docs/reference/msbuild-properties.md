---
title: MSBuild properties
description: Every Bevel MSBuild property you can set in your project file, with defaults.
order: 2
---

```xml title="MySite.csproj"
<PropertyGroup>
  <BevelExportOnPublish>true</BevelExportOnPublish>
</PropertyGroup>
```

You set these in your `.csproj`, in a `Directory.Build.props` file, or on the command line with `-p:Name=value`. They control the build-time data step and the publish export. For settings you write in C#, see <xref:reference/options>. For build problems, see <xref:reference/diagnostics>.

<OptionsTable For="MSBuild" />

> [!NOTE]
> **Why it works this way.** The data step runs inside `dotnet build`, before your project compiles. That is why these are MSBuild properties and not C# options. Your code does not exist yet when the step runs.

## Related

- <xref:reference/cli-and-environment>
