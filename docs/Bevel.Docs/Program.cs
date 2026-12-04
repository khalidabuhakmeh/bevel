using Bevel.Docs;
using Bevel.Pagefind;

// Services: Bevel, social cards, Pagefind (indexes the export; serves the last index in Development).
var builder = WebApplication.CreateBuilder(args);
builder.AddDocsBevel();
builder.Services.AddDocsSocialCards();
builder.Services.AddBevelPagefind(o => o.ForceLanguage = "en");

// Pipeline.
var app = builder.Build();
app.UseStaticFiles();

// Routes: pages, social cards, sitemap and robots.
app.MapDocsPages();
app.MapDocsSocialCards();
app.MapDocsEndpoints();

app.Run();
