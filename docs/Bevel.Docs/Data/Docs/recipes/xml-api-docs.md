---
title: Generate API reference pages from XML docs
description: Parse C# XML documentation files at build time with IBevelDataLoader and render static API reference pages with Razor.
seoTitle: Generate .NET API Reference Pages from XML Docs — Bevel
order: 8
since: "0.1"
---

Turn C# triple-slash XML documentation comments into static API reference pages using a custom `IBevelDataLoader` and
`System.Xml.Linq.XDocument`. Every type becomes a typed C# record on `ISiteData` and renders to plain HTML alongside
your guides.

```xml title="SampleLib/SampleLib.csproj"
<PropertyGroup>
  <GenerateDocumentationFile>true</GenerateDocumentationFile>
</PropertyGroup>
```

```csharp title="ApiDocsSite/Program.cs" nocompile
app.MapStatic<ApiIndexPage>("/api");
app.MapStatic<ApiTypePage>(
    "/api/{Slug}",
    (ISiteData data) => data.ApiTypes);
```

This recipe walks through a two-project setup: a class library (`SampleLib`) that emits XML documentation comments, and
an ASP.NET Core Bevel site (`ApiDocsSite`) that reads the XML file at build time and exports `/api/` plus one page per
type.

## Copy the XML file before prebuild

Enable `GenerateDocumentationFile` in the library project you want to document, then reference it from your Bevel site
and copy its generated XML file into `Data/Api/` before `BevelPrebuild` runs.

::: steps

### Enable XML docs in the library

Add `<GenerateDocumentationFile>true</GenerateDocumentationFile>` to the library `.csproj` so `dotnet build` writes
`SampleLib.xml` next to `SampleLib.dll`.

```xml title="SampleLib/SampleLib.csproj"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <GenerateDocumentationFile>true</GenerateDocumentationFile>
  </PropertyGroup>
</Project>
```

### Reference the library and copy the XML output

In your Bevel site project, add a `ProjectReference` to the library and a `CopyApiXmlDocs` target that runs before
`BevelPrebuild`. Setting `SkipUnchangedFiles="true"` keeps incremental builds fast.

```xml title="ApiDocsSite/ApiDocsSite.csproj"
<Project Sdk="Microsoft.NET.Sdk.Web">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>

  <ItemGroup>
    <PackageReference Include="Bevel" Version="0.15.0" />
    <ProjectReference Include="../SampleLib/SampleLib.csproj" />
  </ItemGroup>

  <Target Name="CopyApiXmlDocs" BeforeTargets="BevelPrebuild">
    <PropertyGroup>
      <LibBin>../SampleLib/bin/$(Configuration)/net10.0</LibBin>
    </PropertyGroup>
    <Copy SourceFiles="$(LibBin)/SampleLib.xml"
          DestinationFolder="Data/Api"
          SkipUnchangedFiles="true" />
  </Target>
</Project>
```

:::

You can copy XML files from as many libraries as you need into `Data/Api/`. The loader below reads every `*.xml` file in
that folder.

## Define the records and XML loader

Put the data records and the `IBevelDataLoader<IReadOnlyList<ApiTypeDoc>>` implementation under `Data/`. Because the
loader reads the XML files directly with `XDocument`, call `context.RegisterInputDirectory` and
`context.RegisterInputFile` so incremental rebuilds rerun whenever a library comment changes.

```csharp title="ApiDocsSite/Data/ApiDocsLoader.cs" nocompile
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Bevel;

namespace ApiDocsSite.Data;

public sealed record ApiParamDoc(string Name, string Description);

public sealed record ApiMemberDoc(
    string Kind,
    string Name,
    string Signature,
    string Summary,
    string Returns,
    IReadOnlyList<ApiParamDoc> Parameters);

public sealed record ApiTypeDoc(
    string Slug,
    string AssemblyName,
    string Namespace,
    string Name,
    string FullName,
    string Summary,
    string Remarks,
    IReadOnlyList<ApiMemberDoc> Members);

public sealed class ApiDocsLoader
    : IBevelDataLoader<IReadOnlyList<ApiTypeDoc>>
{
    public string Name => "ApiTypes";

    public Task<IReadOnlyList<ApiTypeDoc>> LoadAsync(
        BevelLoadContext context,
        CancellationToken cancellationToken = default)
    {
        var dir = context.ResolvePath("Data/Api");
        context.RegisterInputDirectory(dir);

        if (!Directory.Exists(dir))
            return Task.FromResult<IReadOnlyList<ApiTypeDoc>>([]);

        var types = new Dictionary<string, TypeBuilder>(
            StringComparer.Ordinal);
        var files = Directory.EnumerateFiles(dir, "*.xml")
            .OrderBy(p => p, StringComparer.Ordinal);

        foreach (var xmlPath in files)
        {
            context.RegisterInputFile(xmlPath);
            var doc = XDocument.Load(xmlPath);
            var assemblyName = doc.Root?
                .Element("assembly")?
                .Element("name")?.Value?.Trim()
                ?? Path.GetFileNameWithoutExtension(xmlPath);

            foreach (var el in doc.Descendants("member"))
            {
                var id = el.Attribute("name")?.Value;
                if (string.IsNullOrWhiteSpace(id)
                    || id.Length < 3
                    || id[1] != ':')
                    continue;

                var prefix = id[0];
                var symbol = id[2..];

                if (prefix == 'T')
                {
                    var tb = GetOrCreate(
                        types, symbol, assemblyName);
                    tb.Summary = FormatText(el.Element("summary"));
                    tb.Remarks = FormatText(el.Element("remarks"));
                }
                else if (prefix is 'M' or 'P' or 'F' or 'E')
                {
                    var (typeFull, member, sig) =
                        SplitMember(symbol);
                    if (string.IsNullOrEmpty(typeFull))
                        continue;

                    var tb = GetOrCreate(
                        types, typeFull, assemblyName);
                    var isCtor = member == "#ctor";
                    var kind = prefix switch
                    {
                        'M' => isCtor ? "Constructor" : "Method",
                        'P' => "Property",
                        'F' => "Field",
                        'E' => "Event",
                        _ => "Member",
                    };

                    var display = isCtor ? tb.Name : member;
                    var parameters = el.Elements("param")
                        .Select(p => new ApiParamDoc(
                            p.Attribute("name")?.Value?.Trim()
                                ?? "",
                            FormatText(p)))
                        .Where(p => !string.IsNullOrEmpty(p.Name))
                        .ToList();

                    tb.Members.Add(new ApiMemberDoc(
                        kind,
                        display,
                        sig,
                        FormatText(el.Element("summary")),
                        FormatText(el.Element("returns")),
                        parameters));
                }
            }
        }

        var result = types.Values
            .OrderBy(t => t.Namespace,
                StringComparer.OrdinalIgnoreCase)
            .ThenBy(t => t.Name,
                StringComparer.OrdinalIgnoreCase)
            .Select(t => new ApiTypeDoc(
                Slug: ToSlug(t.FullName),
                AssemblyName: t.AssemblyName,
                Namespace: t.Namespace,
                Name: t.Name,
                FullName: t.FullName,
                Summary: t.Summary,
                Remarks: t.Remarks,
                Members: t.Members
                    .OrderBy(m => KindOrder(m.Kind))
                    .ThenBy(m => m.Name,
                        StringComparer.OrdinalIgnoreCase)
                    .ToList()))
            .ToList();

        return Task.FromResult<IReadOnlyList<ApiTypeDoc>>(result);
    }

    private static TypeBuilder GetOrCreate(
        Dictionary<string, TypeBuilder> types,
        string fullName,
        string assemblyName)
    {
        if (types.TryGetValue(fullName, out var existing))
            return existing;

        var dot = fullName.LastIndexOf('.');
        var ns = dot > 0 ? fullName[..dot] : "(global)";
        var name = dot > 0 ? fullName[(dot + 1)..] : fullName;

        var created = new TypeBuilder(
            assemblyName, ns, name, fullName);
        types[fullName] = created;
        return created;
    }

    private static (string Type, string Member, string Sig)
        SplitMember(string symbol)
    {
        var paren = symbol.IndexOf('(');
        var head = paren >= 0 ? symbol[..paren] : symbol;
        var args = paren >= 0 ? symbol[paren..] : "";
        var dot = head.LastIndexOf('.');
        if (dot <= 0)
            return ("", head, symbol);

        var typeFull = head[..dot];
        var member = head[(dot + 1)..];
        var shortType = typeFull[(typeFull.LastIndexOf('.') + 1)..];
        var name = member == "#ctor" ? shortType : member;
        return (typeFull, member, name + FormatArgs(args));
    }

    private static string FormatArgs(string args)
    {
        if (string.IsNullOrEmpty(args))
            return "";

        var clean = Regex.Replace(
            args.Replace('{', '<').Replace('}', '>'),
            @"[A-Za-z0-9_]+\.",
            "");
        return clean.Replace(",", ", ");
    }

    private static string FormatText(XElement? element)
    {
        if (element is null)
            return "";

        var sb = new StringBuilder();
        foreach (var node in element.Nodes())
        {
            if (node is XText text)
            {
                sb.Append(text.Value);
            }
            else if (node is XElement child)
            {
                var local = child.Name.LocalName;
                if (local is "see" or "seealso")
                {
                    var cref = child.Attribute("cref")?.Value
                        ?? child.Value;
                    sb.Append(ShortCref(cref));
                }
                else if (local is "paramref" or "typeparamref")
                {
                    sb.Append(
                        child.Attribute("name")?.Value
                            ?? child.Value);
                }
                else
                {
                    sb.Append(child.Value);
                }
            }
        }

        return Regex.Replace(sb.ToString(), @"\s+", " ").Trim();
    }

    private static string ShortCref(string cref)
    {
        var raw = cref.Length > 2 && cref[1] == ':'
            ? cref[2..]
            : cref;
        var dot = raw.LastIndexOf('.');
        return dot >= 0 ? raw[(dot + 1)..] : raw;
    }

    private static string ToSlug(string fullName)
        => Regex.Replace(
            fullName.ToLowerInvariant(), @"[^a-z0-9]+", "-")
            .Trim('-');

    private static int KindOrder(string kind) => kind switch
    {
        "Constructor" => 0,
        "Property" => 1,
        "Method" => 2,
        "Field" => 3,
        "Event" => 4,
        _ => 5,
    };

    private sealed class TypeBuilder(
        string assemblyName,
        string ns,
        string name,
        string fullName)
    {
        public string AssemblyName { get; } = assemblyName;
        public string Namespace { get; } = ns;
        public string Name { get; } = name;
        public string FullName { get; } = fullName;
        public string Summary { get; set; } = "";
        public string Remarks { get; set; } = "";
        public List<ApiMemberDoc> Members { get; } = [];
    }
}
```

During `dotnet build`, Bevel runs `ApiDocsLoader`, freezes the parsed list into the assembly, and exposes
`IReadOnlyList<ApiTypeDoc> ApiTypes` on `ISiteData`.

## Render the namespace index and type pages

Create two Razor components: an index page grouped by namespace and a detail page for each `ApiTypeDoc`. Add
`data-pagefind-body` on your `<main>` element when you pair the site with <xref:extensions/bevel-pagefind> so every
type and method is searchable.

```razor title="ApiDocsSite/Pages/ApiIndexPage.razor"
@using ApiDocsSite.Data
@layout MainLayout
@inject ISiteData Data
@inject ISiteLinks Links

<h1>API Reference</h1>

@foreach (var ns in Data.ApiTypes.GroupBy(t => t.Namespace))
{
    <section>
        <h2>@ns.Key</h2>
        <ul>
            @foreach (var type in ns)
            {
                <li>
                    <a href="@Links.To(type)">@type.Name</a>
                    @if (!string.IsNullOrEmpty(type.Summary))
                    {
                        <span> — @type.Summary</span>
                    }
                </li>
            }
        </ul>
    </section>
}
```

Each detail page receives its `ApiTypeDoc` through the `Item` parameter and renders constructors, properties, methods,
parameters, and return descriptions:

```razor title="ApiDocsSite/Pages/ApiTypePage.razor"
@using ApiDocsSite.Data
@layout MainLayout

<p><a href="/api/">API Reference</a> / @Item.Namespace</p>
<h1>@Item.Name</h1>
<p><code>@Item.FullName</code> (@Item.AssemblyName)</p>

@if (!string.IsNullOrEmpty(Item.Summary))
{
    <p>@Item.Summary</p>
}

@if (!string.IsNullOrEmpty(Item.Remarks))
{
    <h2>Remarks</h2>
    <p>@Item.Remarks</p>
}

@foreach (var group in Item.Members.GroupBy(m => m.Kind))
{
    <h2>@group.Key</h2>
    @foreach (var member in group)
    {
        <article>
            <h3><code>@member.Signature</code></h3>
            @if (!string.IsNullOrEmpty(member.Summary))
            {
                <p>@member.Summary</p>
            }
            @if (member.Parameters.Count > 0)
            {
                <table>
                    <thead>
                        <tr>
                            <th>Parameter</th>
                            <th>Description</th>
                        </tr>
                    </thead>
                    <tbody>
                        @foreach (var p in member.Parameters)
                        {
                            <tr>
                                <td><code>@p.Name</code></td>
                                <td>@p.Description</td>
                            </tr>
                        }
                    </tbody>
                </table>
            }
            @if (!string.IsNullOrEmpty(member.Returns))
            {
                <p><strong>Returns:</strong> @member.Returns</p>
            }
        </article>
    }
}

@code {
    [Parameter, EditorRequired]
    public ApiTypeDoc Item { get; set; } = default!;
}
```

## Map the routes and export

Register Bevel in `Program.cs`, map `/api` and `/api/{Slug}`, and include `MapSitemap()` so search engines discover
every generated type page.

```csharp title="ApiDocsSite/Program.cs" nocompile
using ApiDocsSite;
using ApiDocsSite.Pages;
using Bevel;

var builder = WebApplication.CreateBuilder(args);

builder.AddBevel(options =>
{
    options.SiteUrl = "https://example.com";
});

var app = builder.Build();

app.MapStatic<HomePage>("/");
app.MapStatic<ApiIndexPage>("/api");
app.MapStatic<ApiTypePage>(
    "/api/{Slug}",
    (ISiteData data) => data.ApiTypes);
app.MapSitemap();

app.Run();
```

Build and export the static HTML output:

```bash title="Terminal"
dotnet build -c Release
dotnet run -c Release --no-build -- --bevel-build dist
```

Bevel writes `dist/api/index.html`, one `index.html` per documented type under `dist/api/{slug}/`, and `dist/sitemap.xml`. Add your own CSS stylesheet in `wwwroot/` to style the namespace sidebar, signatures, and parameter tables.

<Screenshot Src="/img/recipes/xml-api-docs-light.png" Dark="/img/recipes/xml-api-docs-dark.png" Alt="A rendered static API reference page for SampleLib.Catalog.CatalogSearch showing the namespace sidebar on the left, full type name and assembly badges, summary, remarks box, constructor signature with a parameter table, and Properties section." Caption="The exported CatalogSearch API reference page styled with a plain CSS stylesheet in light and dark mode." />

## Related

- <xref:recipes/openapi-docs>
- <xref:content/loaders>
- <xref:pages/page-per-item>
- <xref:recipes/docs-site>
- <xref:extensions/bevel-pagefind>
- <xref:pages/other-files>
- [DocFX alternatives and C# static site generators](/blog/docfx-alternatives-dotnet-static-sites/)
