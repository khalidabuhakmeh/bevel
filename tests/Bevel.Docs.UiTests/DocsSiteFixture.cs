using System.Diagnostics;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.FileProviders;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Bevel.Docs.UiTests;

/// <summary>
/// Serves the exported docs site (its own export in artifacts/ui-docs-site, or $BEVEL_DOCS_SITE) with Kestrel at the root on a random
/// port. Builds the export once per run when it is missing or older than the builder sources (set
/// BEVEL_DOCS_NO_BUILD=1 to require a prebuilt export, e.g. in CI where the docs job produces it).
/// </summary>
public sealed class DocsSiteFixture : IAsyncLifetime
{
    public const string PathBase = "";
    private static readonly (string Source, string Output)[] WatchedSources =
    [
        ("docs/Bevel.Docs/DocsSiteOptions.cs", "index.html"),
        ("docs/Bevel.Docs/Pages/HomePage.razor", "index.html"),
        ("docs/Bevel.Docs/Components/Docs/SocialCardBuilder.razor", "extensions/bevel-socialcards/builder/index.html"),
        ("docs/Bevel.Docs/Components/Docs/JsonLdVisualizer.razor", "extensions/bevel-structureddata/visualizer/index.html"),
        ("docs/Bevel.Docs/Components/Docs/DiagnosticTable.razor", "reference/diagnostics/index.html"),
        ("docs/Bevel.Docs/Data/Markdown/Extensions/TableScrollExtension.cs", "get-started/quickstart/index.html"),
        ("docs/Bevel.Docs/wwwroot/js/social-card-builder.js", "js/social-card-builder.js"),
        ("docs/Bevel.Docs/wwwroot/js/social-card-builder-core.js", "js/social-card-builder-core.js"),
        ("docs/Bevel.Docs/wwwroot/js/jsonld-visualizer.js", "js/jsonld-visualizer.js"),
        ("docs/Bevel.Docs/wwwroot/js/jsonld-visualizer-core.js", "js/jsonld-visualizer-core.js"),
        ("docs/Bevel.Docs/wwwroot/js/home-hero.js", "js/home-hero.js"),
        ("docs/Bevel.Docs/wwwroot/js/site.js", "js/site.js"),
        ("docs/Bevel.Docs/wwwroot/css/home-hero.css", "css/home-hero.css"),
        ("docs/Bevel.Docs/wwwroot/css/site.css", "css/site.css"),
        ("docs/Bevel.Docs/wwwroot/css/docs-components.css", "css/docs-components.css"),
    ];

    private WebApplication? _app;

    public string BaseUrl { get; private set; } = "";
    public string SiteDirectory { get; private set; } = "";
    public string BuilderUrl => BaseUrl + "/extensions/bevel-socialcards/builder/";
    public string VisualizerUrl => BaseUrl + "/extensions/bevel-structureddata/visualizer/";

    public static string RepoRoot { get; } = FindRoot();

    public async ValueTask InitializeAsync()
    {
        if (!BrowserAvailability.ChromiumInstalled && !BrowserAvailability.Required) return; // tests skip; don't build

        SiteDirectory = Path.GetFullPath(Environment.GetEnvironmentVariable("BEVEL_DOCS_SITE")
                                         ?? Path.Combine(RepoRoot, "artifacts", "ui-docs-site"));
        var marker = Path.Combine(SiteDirectory, "extensions", "bevel-socialcards", "builder", "index.html");
        if (NeedsBuild(SiteDirectory, marker))
        {
            if (Environment.GetEnvironmentVariable("BEVEL_DOCS_NO_BUILD") == "1")
                throw new InvalidOperationException($"Docs export missing or stale ({marker}); build it first (eng/docs-build.sh).");
            await BuildExportAsync(SiteDirectory);
            if (!File.Exists(marker)) throw new InvalidOperationException($"Export did not produce {marker}.");
        }

        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        _app = builder.Build();
        _app.UsePathBase(PathBase);
        var files = new PhysicalFileProvider(SiteDirectory);
        _app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = files });
        _app.UseStaticFiles(new StaticFileOptions { FileProvider = files, ServeUnknownFileTypes = true });
        await _app.StartAsync();
        BaseUrl = _app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!
            .Addresses.First().Replace("[::1]", "127.0.0.1") + PathBase;
    }

    public async ValueTask DisposeAsync()
    {
        if (_app is not null) await _app.DisposeAsync();
    }

    private static bool NeedsBuild(string siteDirectory, string marker)
    {
        if (!File.Exists(marker)) return true;
        var fingerprints = LoadFingerprints(siteDirectory);
        foreach (var (source, output) in WatchedSources)
        {
            var resolved = fingerprints is not null && fingerprints.TryGetValue("/" + output, out var fp)
                ? fp.TrimStart('/')
                : output;
            var outPath = Path.Combine(siteDirectory, resolved);
            if (!File.Exists(outPath)) return true;
            if (File.GetLastWriteTimeUtc(Path.Combine(RepoRoot, source)) > File.GetLastWriteTimeUtc(outPath))
                return true;
        }

        return false;
    }

    private static Dictionary<string, string>? LoadFingerprints(string siteDirectory)
    {
        var manifestPath = Path.Combine(siteDirectory, ".bevel-output.json");
        if (!File.Exists(manifestPath)) return null;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(manifestPath));
            if (!doc.RootElement.TryGetProperty("fingerprints", out var fp)) return null;
            return fp.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString()!, StringComparer.Ordinal);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static async Task BuildExportAsync(string output)
    {
        var env = new Dictionary<string, string> { ["ASPNETCORE_ENVIRONMENT"] = "Production" };
        // -nodeReuse:false is an MSBuild switch that `dotnet run` does not forward to its implicit build, so build explicitly first.
        await Proc.RunAsync("dotnet", $"build docs/Bevel.Docs -c Release --nologo -v q {Proc.NoBuildServers}", RepoRoot, env);
        await Proc.RunAsync("dotnet",
            $"run --project docs/Bevel.Docs -c Release --no-build --no-launch-profile {Proc.RunNoBuildServers} -- --bevel-build \"{output}\"",
            RepoRoot, env);
    }

    private static string FindRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Bevel.slnx"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Bevel.slnx not found above " + AppContext.BaseDirectory);
    }
}

[CollectionDefinition(Name)]
public sealed class DocsSiteCollection : ICollectionFixture<DocsSiteFixture>, ICollectionFixture<EmittedFixtureSet>
{
    public const string Name = "docs-site";
}
