using Bevel;
using Bevel.OpenApiDocs;
using Bevel.OpenApiDocs.Pages;
using Bevel.OpenApiDocs.Services;

var builder = WebApplication.CreateBuilder(args);

builder.AddBevel(options =>
{
    options.SiteUrl = "https://petstore.example.com";
    options.OutputStyle = BevelOutputStyle.DirectoryIndex;
});

builder.Services.AddScoped<OpenApiDocs>();

var app = builder.Build();

app.UseStaticFiles();

app.MapStatic<ApiOverviewPage>("/");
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
