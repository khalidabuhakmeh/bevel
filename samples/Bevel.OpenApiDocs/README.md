# Petstore — OpenAPI Docs Sample

A static REST API reference site built with Bevel and `Microsoft.OpenApi`. It reads `Data/OpenApi/openapi.json` at build time through a custom `IBevelDataLoader<OpenApiSpec>`, groups endpoints by OpenAPI tag, and exports one static HTML page per tag alongside the raw spec and sitemap.

## Docs

The walkthrough for this sample is the [OpenAPI docs recipe](https://getbevel.dev/recipes/openapi-docs/).

## Run and export

```sh
# Live in Development:
dotnet run --project samples/Bevel.OpenApiDocs

# Static export into wwwroot/:
dotnet run --project samples/Bevel.OpenApiDocs -c Release -- --bevel-build
```

## Routes

`/`, `/api`, `/api/{slug}`, `/openapi.json`, `/sitemap.xml`, `/robots.txt`.

## Bevel features used

| Feature | Where |
| --- | --- |
| Custom `IBevelDataLoader<OpenApiSpec>` | `Data/OpenApiLoader.cs` |
| Static page per tag | `MapStatic<ApiTagPage>("/api/{Slug}", ...)` in `Program.cs` |
| Raw file export | `/openapi.json` via `BevelResults.Text` |
| SEO | `MapSitemap()` and `MapRobots()` |
