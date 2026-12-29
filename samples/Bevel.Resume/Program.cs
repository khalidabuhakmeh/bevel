using Bevel.Editor;
using Bevel.Images;
using Bevel.Minify;
using Bevel.Resume;
using Bevel.Resume.Data;
using Bevel.Resume.Pages;
using Bevel.Resume.Services;
using Bevel.SocialCards;
using Bevel.StructuredData;

var builder = WebApplication.CreateBuilder(args);

// Render time: <MarkdownContent> needs IBevelMarkdown. DataStartup calls the same helper for build time.
builder.Services.AddSiteMarkdown();

// Responsive WebP avatar variants generated at export time (cached under obj/bevel-images).
builder.Services.AddBevelImages(o =>
{
    o.Widths = [128, 320, 512];
    o.Quality = 85;
});

// Social share cards (1200x630 PNG) matching the Swiss Cobalt monograph palette and Space Grotesk headings.
builder.Services.AddBevelSocialCards(o =>
{
    o.Style = SocialCardStyles.MinimalLight;
    o.SiteName = "Megan Liu";
    o.Stylesheets.Add("cards/card.css");
    o.Fonts.Add(new SocialCardFont("Space Grotesk", "wwwroot/fonts/space-grotesk-latin.woff2", "700"));
});

// JSON-LD: ProfilePage/Person on home, Article + Breadcrumb on case studies.
builder.Services.AddBevelStructuredData(o =>
{
    o.SiteName = "Megan Liu — Principal Systems Engineer";
    o.Language = "en";
});

// Minify HTML and Styles/site.css on export and outside Development.
builder.Services.AddBevelMinify();

builder.Services.AddBevelDevToolsPanel<ResumeDevToolsPanel>();
builder.Services.AddBevelEditor();

builder.AddBevel(options =>
{
    options.PathBase = Environment.GetEnvironmentVariable("BEVEL_PATH_BASE") ?? "";
    options.SiteUrl = Environment.GetEnvironmentVariable("BEVEL_SITE_URL") ?? "https://bevel-resume.example";
    options.OutputStyle = BevelOutputStyle.DirectoryIndex;
    options.LogStats = true;
});

var app = builder.Build();

var pathBase = app.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<BevelOptions>>().Value.PathBase;
if (pathBase.Length > 0) app.UsePathBase(pathBase);

app.UseStaticFiles();
app.MapMinifiedAssets("Styles", "/css", "**/*.css");
app.UseStatusCodePagesWithReExecute("/404.html");

// Static pages
app.MapStatic<HomePage>("/");
app.MapStatic<WorkPage>("/work");
app.MapStatic<CaseStudyPage>("/work/{Slug}", (ISiteData data) => data.Projects);
app.MapStatic<SkillPage>("/skills/{Slug}", (ISiteData data) => data.Projects.Skills);
app.MapStatic<PrintPage>("/print");
app.MapStatic<NotFoundPage>("/404.html");

// Non-HTML static exports derived from the same YAML/Markdown/CSV data
app.MapStatic("/contact.vcf", (ISiteData data) =>
    BevelResults.Text(VCardBuilder.Build(data.Profile), "text/vcard; charset=utf-8"));
app.MapStatic("/resume.json", (ISiteData data, ISiteLinks links) =>
    BevelResults.Json(JsonResumeBuilder.Build(data, links)));

// Share cards
app.MapSocialCards<CaseStudy>("/cards/work/{Slug}.png", (ISiteData data) => data.Projects,
    p => new SocialCardData
    {
        Title = p.Title,
        Description = p.Summary,
        Tags = [p.Year, p.Metric, .. p.Skills.Take(2)]
    });
app.MapSocialCard("/cards/home.png", sp =>
{
    var p = sp.GetRequiredService<ISiteData>().Profile;
    return new SocialCardData
    {
        Title = $"{p.Name} — {p.Role}",
        Description = p.Headline,
        Background = "img/avatar.png",
        Stylesheets = ["cards/card-photo.css"],
        Tags = [p.Location, p.Available ? "Available" : "Resume"]
    };
});

app.MapSitemap();
app.MapRobots();

app.Run();
