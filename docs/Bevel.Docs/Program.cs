using Bevel.Docs;

// Services: Bevel, social cards.
var builder = WebApplication.CreateBuilder(args);
builder.AddDocsBevel();
builder.Services.AddDocsSocialCards();

// Pipeline.
var app = builder.Build();
app.UseStaticFiles();

// Routes: pages, social cards, sitemap and robots.
app.MapDocsPages();
app.MapDocsSocialCards();
app.MapDocsEndpoints();

app.Run();
