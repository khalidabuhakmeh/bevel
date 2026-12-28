---
title: Generate static REST API docs from OpenAPI
seoTitle: "Static OpenAPI & REST API Docs in ASP.NET Core | Bevel"
description: Parse an OpenAPI JSON spec with Microsoft.OpenApi and export static, searchable REST API reference pages in ASP.NET Core with Razor.
order: 12
since: "0.1"
---

Turn an OpenAPI 3.0 or 3.1 JSON document into static, crawlable
REST API reference pages using `Microsoft.OpenApi` and Razor. An
`IBevelDataLoader` exposes the tag routes on `ISiteData`, and your
components render `OpenApiDocument`, `OpenApiOperation`, and
`IOpenApiSchema` directly.

```bash title="Terminal"
dotnet add package Microsoft.OpenApi
```

```csharp title="ApiDocsSite/Program.cs" nocompile
builder.Services.AddScoped<OpenApiDocs>();

app.MapStatic<ApiOverviewPage>("/api");
app.MapStatic<ApiTagPage>(
    "/api/{Slug}",
    (ISiteData data) => data.OpenApi.Tags);
app.MapStatic(
    "/openapi.json",
    (ISiteData data) => BevelResults.Text(
        data.OpenApi.RawJson,
        "application/json; charset=utf-8"));
```

This recipe reads `Data/OpenApi/openapi.json` during `dotnet build`
and exports `/api/`, one `/api/{Slug}/` page per tag, and the raw
`/openapi.json` file next to your guides.

## Why static HTML instead of Swagger UI

Swagger UI runs inside your ASP.NET Core API host so developers can
send test requests to a live server. That is useful in local
development, and most teams disable it in production to keep the
API surface smaller. Static OpenAPI pages publish public,
searchable documentation without running your API.

- **No production API dependency.** Export your reference to a CDN,
  GitHub Pages, or object storage. Docs stay online during API
  deploys and never expose an interactive test console on your
  production host.
- **Real URLs and full-text search.** Swagger UI renders a single
  client-side JavaScript view, so search engines, link previews,
  and static site search struggle to index individual endpoints.
  Pre-rendered HTML gives every tag its own URL, title, and social
  card, and drops straight into your Pagefind index alongside your
  guides.
- **One site, one layout.** Because Razor renders
  `OpenApiDocument` directly, your REST reference shares your
  navigation, CSS, light and dark themes, and cross-links with the
  rest of your documentation instead of sending readers to a
  separate viewer.
- **Fast loads on large specs.** Browsers receive plain HTML with
  no client-side JSON parsing or viewer bundle to boot before the
  first endpoint appears.

Keep Swagger UI enabled in development or staging when you want an
interactive "Try it out" console. Export static Bevel pages for
your published documentation, and serve `/openapi.json` beside them
so consumers can import the spec into HTTP clients or code
generators.

## Copy or generate openapi.json before prebuild

Start with any OpenAPI 3.x JSON document at
`Data/OpenApi/openapi.json`. You can commit a spec file directly or
emit it from an ASP.NET Core Web API project during build.

::: steps

### Emit openapi.json from your Web API project

In your API project, install `Microsoft.AspNetCore.OpenApi` and
`Microsoft.Extensions.ApiDescription.Server`, then set
`OpenApiDocumentsDirectory` so `dotnet build` writes the spec to
disk.

```xml title="SampleApi/SampleApi.csproj"
<PropertyGroup>
  <OpenApiGenerateDocuments>true</OpenApiGenerateDocuments>
  <OpenApiDocumentsDirectory>
    $(MSBuildProjectDirectory)/obj/openapi
  </OpenApiDocumentsDirectory>
</PropertyGroup>
```

### Copy the spec before BevelPrebuild

In your Bevel site `.csproj`, copy the generated JSON into
`Data/OpenApi/openapi.json` before `BevelPrebuild` runs. Use
`SkipUnchangedFiles="true"` to keep incremental builds fast.

```xml title="ApiDocsSite/ApiDocsSite.csproj"
<Target Name="CopyOpenApiSpec" BeforeTargets="BevelPrebuild">
  <Copy
    SourceFiles="../SampleApi/obj/openapi/SampleApi.json"
    DestinationFiles="Data/OpenApi/openapi.json"
    SkipUnchangedFiles="true" />
</Target>
```

:::

If you already maintain `openapi.json` by hand or download it from
another service, skip the MSBuild target and place the file at
`Data/OpenApi/openapi.json`.

## Load tag routes and parse OpenApiDocument

Bevel serializes every `ISiteData` dataset to JSON at build time
([[BEVEL050]]). Because `OpenApiDocument` contains `$ref` graphs
and interface properties such as `IOpenApiSchema` that do not
round-trip through `System.Text.Json`, keep the dataset small: store
only the raw JSON string and the list of `ApiTag` routes.

```csharp title="ApiDocsSite/Data/OpenApiLoader.cs" nocompile
using System.Text.RegularExpressions;
using Bevel;
using Microsoft.OpenApi;

namespace ApiDocsSite.Data;

public sealed record ApiTag(
    string Slug,
    string Name,
    string Description);

public sealed record OpenApiSpec(
    string RawJson,
    IReadOnlyList<ApiTag> Tags);

public sealed class OpenApiLoader : IBevelDataLoader<OpenApiSpec>
{
    public string Name => "OpenApi";

    public async Task<OpenApiSpec> LoadAsync(
        BevelLoadContext context,
        CancellationToken cancellationToken = default)
    {
        var path = context.ResolvePath("Data/OpenApi/openapi.json");
        context.RegisterInputFile(path);

        if (!File.Exists(path))
            return new OpenApiSpec("{}", []);

        var raw = await File.ReadAllTextAsync(
            path, cancellationToken);
        var result = OpenApiDocument.Parse(raw, "json");
        var doc = result.Document;

        if (doc is null)
            return new OpenApiSpec(raw, []);

        var descriptions = (doc.Tags
                ?? Enumerable.Empty<OpenApiTag>())
            .Where(t => !string.IsNullOrWhiteSpace(t.Name))
            .ToDictionary(
                t => t.Name!,
                t => t.Description ?? "",
                StringComparer.OrdinalIgnoreCase);

        var tagNames = (doc.Paths?.Values
                ?? Enumerable.Empty<IOpenApiPathItem>())
            .SelectMany(p => p.Operations?.Values
                ?? Enumerable.Empty<OpenApiOperation>())
            .Select(op => op.Tags?.FirstOrDefault()?.Name
                ?? "General")
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(n => n, StringComparer.OrdinalIgnoreCase);

        var tags = tagNames
            .Select(name => new ApiTag(
                Slug: ToSlug(name),
                Name: name,
                Description: descriptions.GetValueOrDefault(
                    name, "")))
            .ToList();

        return new OpenApiSpec(raw, tags);
    }

    private static string ToSlug(string value)
        => Regex.Replace(
            value.ToLowerInvariant(), @"[^a-z0-9]+", "-")
            .Trim('-');
}
```

Next, add a small scoped service that parses `Data.OpenApi.RawJson`
into a live `OpenApiDocument` once per request or export page. That
gives your Razor components direct access to `Microsoft.OpenApi`
types (`OpenApiDocument`, `OpenApiOperation`, `IOpenApiParameter`,
`IOpenApiSchema`, `IOpenApiResponse`) and stays in sync with
Development live reload when `openapi.json` changes.

```csharp title="ApiDocsSite/Services/OpenApiDocs.cs" nocompile
using Microsoft.OpenApi;

namespace ApiDocsSite.Services;

public sealed class OpenApiDocs(ISiteData data)
{
    private readonly Lazy<OpenApiDocument> _document = new(() =>
        OpenApiDocument.Parse(data.OpenApi.RawJson, "json")
            .Document ?? new OpenApiDocument());

    public OpenApiDocument Document => _document.Value;

    public string ServerUrl =>
        Document.Servers?.FirstOrDefault()?.Url?.TrimEnd('/')
        ?? "https://api.example.com";

    public IEnumerable<(string Path, HttpMethod Method,
        OpenApiOperation Operation)> OperationsFor(string tagName)
    {
        foreach (var (path, item) in Document.Paths
            .OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            if (item.Operations is null) continue;
            foreach (var (method, op) in item.Operations)
            {
                var tag = op.Tags?.FirstOrDefault()?.Name
                    ?? "General";
                if (tag.Equals(tagName,
                    StringComparison.OrdinalIgnoreCase))
                    yield return (path, method, op);
            }
        }
    }
}
```

## Render the API overview and endpoint pages

Add two Razor components. The overview page reads `Document.Info`
and lists every `ApiTag` route with a link to `/openapi.json`.

```razor title="ApiDocsSite/Pages/ApiOverviewPage.razor"
@using ApiDocsSite.Services
@layout MainLayout
@inject OpenApiDocs Api
@inject ISiteData Data
@inject ISiteLinks Links

<main data-pagefind-body>
  <h1>@Api.Document.Info.Title</h1>
  <p>Version @Api.Document.Info.Version · @Api.ServerUrl</p>
  @if (!string.IsNullOrEmpty(Api.Document.Info.Description))
  {
    <p>@Api.Document.Info.Description</p>
  }
  <p><a href="/openapi.json">Download openapi.json</a></p>

  <h2>Endpoints by group</h2>
  <ul>
    @foreach (var tag in Data.OpenApi.Tags)
    {
      <li>
        <a href="@Links.To(tag)">@tag.Name</a>
        @if (!string.IsNullOrEmpty(tag.Description))
        {
          <span> — @tag.Description</span>
        }
      </li>
    }
  </ul>
</main>
```

Each tag page receives its `ApiTag` route item, calls
`Api.OperationsFor(Item.Name)`, and renders the `Microsoft.OpenApi`
objects directly. Add `data-pagefind-body` on `<main>` so search
engines and <xref:extensions/bevel-pagefind> index every endpoint
and parameter.

```razor title="ApiDocsSite/Pages/ApiTagPage.razor"
@using ApiDocsSite.Data
@using ApiDocsSite.Services
@layout MainLayout
@inject OpenApiDocs Api

<main data-pagefind-body>
  <p><a href="/api/">API Reference</a> / @Item.Name</p>
  <h1>@Item.Name</h1>
  @if (!string.IsNullOrEmpty(Item.Description))
  {
    <p>@Item.Description</p>
  }

  @foreach (var (path, method, op) in Api.OperationsFor(Item.Name))
  {
    <section>
      <h2><code>@method.Method @path</code></h2>
      @if (!string.IsNullOrEmpty(op.Summary))
      {
        <p><strong>@op.Summary</strong></p>
      }
      @if (!string.IsNullOrEmpty(op.Description))
      {
        <p>@op.Description</p>
      }
      <pre><code>curl -X @method.Method \
        "@Api.ServerUrl@path"</code></pre>

      @if (op.Parameters is { Count: > 0 } parameters)
      {
        <h3>Parameters</h3>
        <table>
          <thead>
            <tr>
              <th>Name</th>
              <th>In</th>
              <th>Type</th>
              <th>Description</th>
            </tr>
          </thead>
          <tbody>
            @foreach (var p in parameters)
            {
              <tr>
                <td>
                  <code>@p.Name</code>@(p.Required ? " *" : "")
                </td>
                <td>@p.In</td>
                <td><code>@p.Schema?.Type</code></td>
                <td>@p.Description</td>
              </tr>
            }
          </tbody>
        </table>
      }

      @if (op.RequestBody?.Content is { Count: > 0 } content)
      {
        var entry = content.First();
        var schema = entry.Value.Schema;
        if (schema?.Properties is { Count: > 0 } props)
        {
          <h3>Request body (@entry.Key)</h3>
          <table>
            <thead>
              <tr>
                <th>Field</th>
                <th>Type</th>
                <th>Description</th>
              </tr>
            </thead>
            <tbody>
              @foreach (var (name, field) in props)
              {
                var req = schema.Required?.Contains(name) == true;
                <tr>
                  <td>
                    <code>@name</code>@(req ? " *" : "")
                  </td>
                  <td><code>@field.Type</code></td>
                  <td>@field.Description</td>
                </tr>
              }
            </tbody>
          </table>
        }
      }

      @if (op.Responses is { Count: > 0 } responses)
      {
        <h3>Responses</h3>
        <ul>
          @foreach (var (statusCode, res) in responses)
          {
            <li><code>@statusCode</code> — @res.Description</li>
          }
        </ul>
      }
    </section>
  }
</main>

@code {
    [Parameter, EditorRequired]
    public ApiTag Item { get; set; } = default!;
}
```

## Map the routes, raw spec, and search

Register Bevel, `OpenApiDocs`, and optional
<xref:extensions/bevel-pagefind> search in `Program.cs`, then map
the overview, each tag page, `/openapi.json`, and `sitemap.xml`.

```csharp title="ApiDocsSite/Program.cs" nocompile
using ApiDocsSite;
using ApiDocsSite.Pages;
using ApiDocsSite.Services;
using Bevel;
using Bevel.Pagefind;

var builder = WebApplication.CreateBuilder(args);

builder.AddBevel(o => o.SiteUrl = "https://example.com");
builder.Services.AddBevelPagefind();
builder.Services.AddScoped<OpenApiDocs>();

var app = builder.Build();

app.MapStatic<HomePage>("/");
app.MapStatic<ApiOverviewPage>("/api");
app.MapStatic<ApiTagPage>(
    "/api/{Slug}",
    (ISiteData data) => data.OpenApi.Tags);
app.MapStatic(
    "/openapi.json",
    (ISiteData data) => BevelResults.Text(
        data.OpenApi.RawJson,
        "application/json; charset=utf-8"));
app.MapSitemap();

app.Run();
```

## Build and export

Build in Release and export the static HTML site, raw spec, sitemap,
and Pagefind search index:

```bash title="Terminal"
dotnet build -c Release
dotnet run -c Release --no-build --no-launch-profile \
  -- --bevel-build dist
```

Bevel writes `dist/api/index.html`, one `dist/api/{slug}/index.html`
page per tag, `dist/openapi.json`, `dist/sitemap.xml`, and the
Pagefind index under `dist/pagefind/`.

See the full Swagger Petstore sample under `samples/Bevel.OpenApiDocs`
in the Bevel repository.

<Screenshot Src="/img/recipes/openapi-docs-light.png" Dark="/img/recipes/openapi-docs-dark.png" Alt="A rendered static OpenAPI reference page for the Swagger Petstore pet endpoints showing the tag sidebar on the left with pet selected, version and server badges, and endpoint cards for POST and PUT /pet with HTTP method pills, curl commands, request body schema fields, and response codes." Caption="The exported Swagger Petstore pet endpoints page styled with a plain CSS stylesheet in light and dark mode." />

> [!TIP]
> Pair this loader with <xref:recipes/xml-api-docs> and
> <xref:recipes/docs-site> to ship conceptual Markdown guides, C#
> library reference pages, and static REST API docs in one Bevel
> export.

## Related

- <xref:recipes/xml-api-docs>
- <xref:recipes/docs-site>
- <xref:content/loaders>
- <xref:pages/page-per-item>
- <xref:pages/other-files>
- <xref:extensions/bevel-pagefind>
- [DocFX alternatives and C# static site generators](/blog/docfx-alternatives-dotnet-static-sites/)
