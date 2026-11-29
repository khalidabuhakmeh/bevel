---
title: Options
description: Every BevelOptions setting with its type, default and meaning.
order: 1
---

```csharp title="Program.cs"
builder.AddBevel(options =>
{
    options.PathBase = "/repo";
    options.SiteUrl = "https://me.github.io";
});
```

You set these in the callback you pass to `builder.AddBevel(...)`. Each row shows the type, the default and what the setting does. Project-file settings live on <xref:reference/msbuild-properties>.

Use `AddBevel` on the `WebApplicationBuilder`, not on `IServiceCollection`. The builder version makes export mode work.

<OptionsTable For="BevelOptions" />

> [!NOTE]
> **Why it works this way.** Bevel decides export mode lazily, from your options plus the command line. It never runs your callback early, so the values you set are the values it uses.

## Related

- <xref:reference/msbuild-properties>
- <xref:reference/cli-and-environment>
- <xref:reference/attributes>
