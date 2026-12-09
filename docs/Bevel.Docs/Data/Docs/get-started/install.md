---
title: Install
seoTitle: "Install Bevel for .NET 10 and ASP.NET Core"
description: Add the Bevel package to an ASP.NET Core project, or install the project templates.
order: 2
since: "0.1"
---

> [!NOTE]
> **Pre-1.0.** APIs may still change between minor versions. Check the [changelog](https://github.com/khalidabuhakmeh/bevel/blob/main/CHANGELOG.md) when you upgrade.

Add the `Bevel` package to an existing ASP.NET Core project:

```bash title="Terminal"
dotnet add package Bevel
```

You need the .NET 10 SDK or later and an ASP.NET Core project that uses the Web SDK (`Microsoft.NET.Sdk.Web`). Start one with `dotnet new web` if you do not have one.

## Install the templates

You can skip the manual setup. The templates create a working site for you:

```bash title="Terminal"
dotnet new install Bevel.Templates
dotnet new bevel -n MySite
```

Each template references the `Bevel` package version it shipped with. See the <xref:get-started/quickstart> for the options.

## Check the install

```bash title="Terminal"
dotnet build
```

The first build runs Bevel's prebuild. It finds nothing to do in an empty project and still succeeds.

## Related

- <xref:get-started/quickstart>
- <xref:get-started/how-bevel-works>
