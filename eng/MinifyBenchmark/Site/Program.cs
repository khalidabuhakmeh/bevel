// Prism sample site for the Bevel.Minify benchmark.
//   MINIFY_BENCH_MODE=before|assets|bundled  MINIFY_BENCH_OUT=<dir>  dotnet run --project eng/MinifyBenchmark/Site
// Exports the site to <dir> and exits. Driven by eng/MinifyBenchmark/Runner.
using Bevel;
using Bevel.Minify;
using MinifyBenchmark.Site;
using MinifyBenchmark.Site.Pages;

var modeText = Environment.GetEnvironmentVariable("MINIFY_BENCH_MODE") ?? args.FirstOrDefault() ?? "before";
var outDir = Environment.GetEnvironmentVariable("MINIFY_BENCH_OUT") ?? (args.Length > 1 ? args[1] : null)
    ?? throw new InvalidOperationException("Set MINIFY_BENCH_OUT to the export directory.");
var mode = new BenchMode(Enum.Parse<BenchModeKind>(modeText, ignoreCase: true));

// Source CSS/JS live next to the project (not in wwwroot), so resolve the content root from the project file.
var projectDir = FindProjectDir();
var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = projectDir, Args = args });
builder.WebHost.UseUrls("http://127.0.0.1:0");
builder.Logging.SetMinimumLevel(LogLevel.Warning);
builder.Services.AddSingleton(mode);
builder.Services.AddBevel(o =>
{
    o.ExportOnStart = false;
    o.OutputPath = Path.GetFullPath(outDir);
    o.CopyStaticAssets = false;
    // "before": copy the raw files untouched. The other modes map minified routes instead.
    if (mode.Kind == BenchModeKind.Before)
    {
        o.AssetFolders.Add(new BevelAssetFolder("Styles", "/css", "**/*.css"));
        o.AssetFolders.Add(new BevelAssetFolder("Scripts", "/js", "**/*.js"));
    }
});

if (mode.Kind != BenchModeKind.Before)
    builder.Services.AddBevelMinify(o => o.OnError = BevelMinifyErrorPolicy.Fail);

var app = builder.Build();

app.MapStatic<HomePage>("/");
app.MapStatic<GuidesPage>("/guides");
app.MapStatic<PricingPage>("/pricing");

switch (mode.Kind)
{
    case BenchModeKind.Assets:
        app.MapMinifiedAssets("Styles", "/css", "**/*.css");
        app.MapMinifiedAssets("Scripts", "/js", "**/*.js");
        break;
    case BenchModeKind.Bundled:
        app.MapMinifiedCss("/css/all.css", ["Styles/tokens.css", "Styles/base.css", "Styles/layout.css", "Styles/components.css"]);
        app.MapMinifiedJs("/js/app.js", ["Scripts/theme.js", "Scripts/search.js", "Scripts/components.js", "Scripts/telemetry.js"]);
        break;
}

await app.StartAsync();
var result = await app.ExportStaticSiteAsync(Path.GetFullPath(outDir));
Console.WriteLine($"{mode.Kind}: exported {result.Files.Count} files to {outDir}");
await app.StopAsync();

static string FindProjectDir()
{
    foreach (var start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        for (var dir = new DirectoryInfo(start); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "MinifyBenchmark.Site.csproj"))) return dir.FullName;
    throw new InvalidOperationException("MinifyBenchmark.Site.csproj not found above the working directory.");
}
