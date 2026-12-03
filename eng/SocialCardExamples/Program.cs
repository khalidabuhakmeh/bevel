// Renders the non-Latin example cards with the real Bevel.SocialCards package (Task 18).
//   dotnet run --project eng/SocialCardExamples -c Release
// Writes docs/Bevel.Docs/wwwroot/img/social-card-examples/{arabic,japanese,chinese,emoji,missing-glyphs}.png and
// missing-glyphs.log.txt (the BEVEL104 warning the failure case logs). Output is deterministic.
using System.Text.Json;
using Bevel;
using Bevel.SocialCards;
using Microsoft.Extensions.Logging;
using SocialCardExamples.Templates;

var repo = FindRepoRoot();
var docs = Path.Combine(repo, "docs", "Bevel.Docs");
var outDir = Path.Combine(docs, "wwwroot", "img", "social-card-examples");
Directory.CreateDirectory(outDir);

var examples = JsonSerializer.Deserialize<List<Example>>(File.ReadAllText(Path.Combine(repo, "eng", "SocialCardExamples", "examples.json")),
    new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;

const string FontDir = "wwwroot/fonts/social-card-examples/";

foreach (var ex in examples)
{
    var logs = new LogSink();
    var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = docs, WebRootPath = Path.Combine(docs, "wwwroot") });
    builder.WebHost.UseUrls("http://127.0.0.1:0");
    builder.Logging.ClearProviders();
    builder.Logging.AddProvider(logs);
    builder.Services.AddBevel(o =>
    {
        o.ExportOnStart = false;
        o.OutputPath = Path.Combine(Path.GetTempPath(), "bevel-card-examples-site");
    });
    builder.Services.AddBevelSocialCards(o =>
    {
        o.Style = SocialCardStyles.Bevel;
        o.CacheEnabled = false; // always render, never reuse a stored PNG
        switch (ex.Name)
        {
            // Each script: register the font (an @font-face is emitted for you), then add it to the font stack in a stylesheet.
            case "arabic":
                o.Fonts.Add(new SocialCardFont("Noto Sans Arabic", FontDir + "NotoSansArabic-subset.woff2", Weight: "400 700"));
                o.Stylesheets.Add("fonts/social-card-examples/arabic.css");
                break;
            case "japanese":
                o.Fonts.Add(new SocialCardFont("Noto Sans JP", FontDir + "NotoSansJP-subset.woff2", Weight: "400 700"));
                o.Stylesheets.Add("fonts/social-card-examples/japanese.css");
                break;
            case "chinese":
                o.Fonts.Add(new SocialCardFont("Noto Sans SC", FontDir + "NotoSansSC-subset.woff2", Weight: "400 700"));
                o.Stylesheets.Add("fonts/social-card-examples/chinese.css");
                break;
            case "emoji":
                // @font-face with unicode-range lives in the stylesheet (o.Fonts cannot express unicode-range).
                o.Stylesheets.Add("fonts/social-card-examples/emoji.css");
                break;
            case "missing-glyphs":
                break; // Japanese text and no CJK font: the default stack (Inter, Arimo) has no kanji or kana, so the card shows boxes.
        }
    });
    var app = builder.Build();
    app.MapSocialCard($"/cards/{ex.Name}.png", _ => new SocialCardData
    {
        Title = ex.Title,
        Description = ex.Description,
        SiteName = ex.SiteName,
        Tags = ex.Tags,
        Dir = ex.Dir,
    });
    await app.StartAsync();
    var address = app.Urls.First();
    using var http = new HttpClient { BaseAddress = new Uri(address) };
    var png = await http.GetByteArrayAsync($"/cards/{ex.Name}.png");
    await File.WriteAllBytesAsync(Path.Combine(outDir, ex.Name + ".png"), png);
    await app.StopAsync();
    await app.DisposeAsync();

    var glyphLines = logs.Lines.Where(l => l.Contains("BEVEL104", StringComparison.Ordinal)).ToArray();
    Console.WriteLine($"{ex.Name}.png  {png.Length} bytes  BEVEL104 warnings: {glyphLines.Length}");
    var logPath = Path.Combine(outDir, ex.Name + ".log.txt");
    if (glyphLines.Length > 0) await File.WriteAllTextAsync(logPath, string.Join('\n', glyphLines) + "\n");
    else if (File.Exists(logPath)) File.Delete(logPath);
    if (glyphLines.Length > 0 != (ex.Name == "missing-glyphs"))
    {
        Console.Error.WriteLine($"Unexpected BEVEL104 state for {ex.Name}.");
        Environment.ExitCode = 1;
    }
}

// Recipe examples (extra data, unique cards) use their own web root, eng/SocialCardExamples/wwwroot (cards/*.css), and are
// written next to the non-Latin examples as extra-data.png and unique-{home,launch,blog}.png.
var recipeRoot = Path.Combine(repo, "eng", "SocialCardExamples");
await RenderRecipeAsync("unique-home", "/cards/unique-home.png",
    o => o.Stylesheets.Add("cards/hero.css"),
    app => app.MapSocialCard("/cards/unique-home.png", _ => new SocialCardData
    {
        Title = "Build static sites with ASP.NET Core",
        Description = "Razor components, typed content and one command to export.",
    }).UseTemplate<HeroCard>());
await RenderRecipeAsync("unique-launch", "/cards/unique-launch.png",
    o =>
    {
        o.AddTemplate<LaunchCard>("launch");
        o.Stylesheets.Add("cards/launch.css");
    },
    app => app.MapSocialCard("/cards/unique-launch.png", _ => new SocialCardData
    {
        Title = "Bevel 1.0 is here",
        Description = "Stable APIs, faster exports and social cards built in.",
        Template = "launch",
        Layout = new SocialCardLayout { ShowTags = false },
    }));
await RenderRecipeAsync("unique-blog", "/cards/blog.png",
    _ => { },
    app => app.MapSocialCard("/cards/blog.png", _ => new SocialCardData
    {
        Title = "The Bevel blog",
        Description = "Release notes, tutorials and the thinking behind Bevel.",
        Tags = ["news", "tutorials"],
        Layout = new SocialCardLayout { ShowDate = false },
    }));
await RenderRecipeAsync("extra-data", "/cards/extra-data.png",
    o =>
    {
        o.UseTemplate<PostCard>();
        o.Stylesheets.Add("cards/post.css");
    },
    app => app.MapSocialCard("/cards/extra-data.png", _ => new PostCardData
    {
        Title = "Ship social cards without leaving C#",
        Description = "Add an author and a reading time to the card with your own data type.",
        Tags = ["tutorial"],
        Author = "Khalid Abuhakmeh",
        ReadingMinutes = 6,
    }));

// Style gallery (Task 25): the same sample card in each of the 7 presets -> wwwroot/img/social-card-styles/{style}.png.
var stylesDir = Path.Combine(docs, "wwwroot", "img", "social-card-styles");
Directory.CreateDirectory(stylesDir);
foreach (var style in SocialCardStyles.All)
{
    var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = recipeRoot, WebRootPath = Path.Combine(recipeRoot, "wwwroot") });
    builder.WebHost.UseUrls("http://127.0.0.1:0");
    builder.Logging.ClearProviders();
    builder.Services.AddBevel(o =>
    {
        o.ExportOnStart = false;
        o.OutputPath = Path.Combine(Path.GetTempPath(), "bevel-card-examples-site");
    });
    builder.Services.AddBevelSocialCards(o =>
    {
        o.Style = style;
        o.SiteName = "Bevel blog";
        o.CacheEnabled = false;
    });
    var app = builder.Build();
    app.MapSocialCard("/cards/style.png", _ => new SocialCardData
    {
        Title = "Build a fast static site with ASP.NET Core",
        Description = "Razor components, typed content and one command to export.",
        Date = new DateTimeOffset(2026, 12, 3, 0, 0, 0, TimeSpan.Zero),
        Tags = ["tutorial", "static sites"],
    });
    await app.StartAsync();
    using var http = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };
    var png = await http.GetByteArrayAsync("/cards/style.png");
    await File.WriteAllBytesAsync(Path.Combine(stylesDir, style.Name + ".png"), png);
    await app.StopAsync();
    await app.DisposeAsync();
    Console.WriteLine($"style {style.Name}.png  {png.Length} bytes");
}

async Task RenderRecipeAsync(string name, string route, Action<BevelSocialCardOptions> configure, Action<WebApplication> map)
{
    var builder = WebApplication.CreateBuilder(new WebApplicationOptions
    {
        ContentRootPath = recipeRoot,
        WebRootPath = Path.Combine(recipeRoot, "wwwroot"),
    });
    builder.WebHost.UseUrls("http://127.0.0.1:0");
    builder.Logging.ClearProviders();
    builder.Services.AddBevel(o =>
    {
        o.ExportOnStart = false;
        o.OutputPath = Path.Combine(Path.GetTempPath(), "bevel-card-examples-site");
    });
    builder.Services.AddBevelSocialCards(o =>
    {
        o.Style = SocialCardStyles.Bevel;
        o.SiteName = "Bevel blog";
        o.CacheEnabled = false;
        configure(o);
    });
    var app = builder.Build();
    map(app);
    await app.StartAsync();
    using var http = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };
    var png = await http.GetByteArrayAsync(route);
    await File.WriteAllBytesAsync(Path.Combine(outDir, name + ".png"), png);
    await app.StopAsync();
    await app.DisposeAsync();
    Console.WriteLine($"{name}.png  {png.Length} bytes");
}

static string FindRepoRoot()
{
    var dir = new DirectoryInfo(AppContext.BaseDirectory);
    while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Bevel.slnx"))) dir = dir.Parent;
    return dir?.FullName ?? throw new InvalidOperationException("Run from inside the Bevel repository.");
}

internal sealed record Example(string Name, string Title, string Description, string SiteName, string[] Tags, string? Dir);

internal sealed class LogSink : ILoggerProvider, ILogger
{
    public List<string> Lines { get; } = [];
    public ILogger CreateLogger(string categoryName) => this;
    public void Dispose() { }
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    public bool IsEnabled(LogLevel logLevel) => true;
    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        lock (Lines) Lines.Add(formatter(state, exception));
    }
}
