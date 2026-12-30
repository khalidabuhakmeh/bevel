using Bevel.Editor;
using Bevel.Images;
using Bevel.Minify;
using Bevel.Resume;
using Bevel.Resume.Data;
using Bevel.Resume.Pages;
using Bevel.Resume.Services;
using Bevel.SocialCards;
using Bevel.StructuredData;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

// Render time: <MarkdownContent> needs IBevelMarkdown. DataStartup calls the same helper for build time.
builder.Services.AddSiteMarkdown();

// Generate responsive WebP avatar variants at export time (cached under obj/bevel-images).
builder.Services.AddBevelImages(options =>
{
    options.Widths = [128, 320, 512];
    options.Quality = 85;
});

// Social share cards (1200x630 PNG) matching the Swiss Cobalt palette and Space Grotesk headings.
builder.Services.AddBevelSocialCards(options =>
{
    options.Style = SocialCardStyles.MinimalLight;
    options.SiteName = "Megan Liu";
    options.Stylesheets.Add("cards/card.css"); // web-root relative
    options.Fonts.Add(new SocialCardFont("Space Grotesk", "wwwroot/fonts/space-grotesk-latin.woff2", "700"));
});

// Global WebSite metadata; ProfilePage/Person and Article/Breadcrumb nodes are emitted per page.
builder.Services.AddBevelStructuredData(options =>
{
    options.SiteName = "Megan Liu — Principal Systems Engineer";
    options.Language = "en";
});

// Minify exported HTML and compile Styles/site.css into /css/site.css outside Development.
builder.Services.AddBevelMinify();

// Development-only DevTools panel and local inline data editor (<Editable>).
builder.Services.AddBevelDevToolsPanel<ResumeDevToolsPanel>();
builder.Services.AddBevelEditor();

builder.AddBevel(options =>
{
    // Support sub-path hosting (for example GitHub Pages project sites) via environment variables.
    options.PathBase = Environment.GetEnvironmentVariable("BEVEL_PATH_BASE") ?? "";
    options.SiteUrl = Environment.GetEnvironmentVariable("BEVEL_SITE_URL") ?? "https://bevel-resume.example";
    options.OutputStyle = BevelOutputStyle.DirectoryIndex;
    options.LogStats = true;
});

var app = builder.Build();

// Bevel never calls UsePathBase itself, so apply it when serving live under a sub-path.
var pathBase = app.Services.GetRequiredService<IOptions<BevelOptions>>().Value.PathBase;
if (pathBase.Length > 0) app.UsePathBase(pathBase);

app.UseStaticFiles();
app.MapMinifiedAssets("Styles", "/css", "**/*.css");
app.UseStatusCodePagesWithReExecute("/404.html");

// Pages
app.MapStatic<HomePage>("/");
app.MapStatic<WorkPage>("/work");
app.MapStatic<CaseStudyPage>("/work/{Slug}", (ISiteData data) => data.Projects);
app.MapStatic<SkillPage>("/skills/{Slug}", (ISiteData data) => data.Projects.Skills);
app.MapStatic<PrintPage>("/print");
app.MapStatic<NotFoundPage>("/404.html");

// Data routes derived from the same YAML, Markdown, and CSV sources.
app.MapStatic("/contact.vcf", (ISiteData data) =>
    BevelResults.Text(VCardBuilder.Build(data.Profile), "text/vcard; charset=utf-8"));
app.MapStatic("/resume.json", (ISiteData data, ISiteLinks links) =>
    BevelResults.Json(JsonResumeBuilder.Build(data, links)));

// Social cards
app.MapSocialCards<CaseStudy>("/cards/work/{Slug}.png", (ISiteData data) => data.Projects,
    caseStudy => new SocialCardData
    {
        Title = caseStudy.Title,
        Description = caseStudy.Summary,
        Tags = [caseStudy.Year, caseStudy.Metric, .. caseStudy.Skills.Take(2)]
    });
app.MapSocialCard("/cards/home.png", services =>
{
    var profile = services.GetRequiredService<ISiteData>().Profile;
    return new SocialCardData
    {
        Title = $"{profile.Name} — {profile.Role}",
        Description = profile.Headline,
        Background = "img/avatar.png",
        Stylesheets = ["cards/card-photo.css"],
        Tags = [profile.Location, profile.Available ? "Available" : "Resume"]
    };
});

// SEO
app.MapSitemap();
app.MapRobots();

app.Run();
