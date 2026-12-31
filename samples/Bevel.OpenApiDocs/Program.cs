using Bevel.OpenApiDocs;
using Bevel.OpenApiDocs.Pages;
using Bevel.OpenApiDocs.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddScoped<OpenApiDocs>();

builder.AddBevel(options =>
{
    options.SiteUrl = Environment.GetEnvironmentVariable("BEVEL_SITE_URL") ?? "https://petstore.example.com";
    options.OutputStyle = BevelOutputStyle.DirectoryIndex;
    options.LogStats = true;
});

var app = builder.Build();

app.UseStaticFiles();

// Pages
app.MapStatic<ApiOverviewPage>("/");
app.MapStatic<ApiOverviewPage>("/api");
app.MapStatic<ApiTagPage>("/api/{Slug}", (ISiteData data) => data.OpenApi.Tags);

// OpenAPI spec & SEO
app.MapStatic("/openapi.json", (ISiteData data) =>
    BevelResults.Text(data.OpenApi.RawJson, "application/json; charset=utf-8"));
app.MapSitemap();
app.MapRobots();

app.Run();
