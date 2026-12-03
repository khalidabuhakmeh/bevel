using System.Diagnostics;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.FileProviders;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Bevel.Docs.UiTests;

/// <summary>
/// Serves the exported docs site (its own export in artifacts/ui-docs-site, or $BEVEL_DOCS_SITE) with Kestrel under /bevel on a random
/// port. Builds the export once per run when it is missing or older than the builder sources (set
/// BEVEL_DOCS_NO_BUILD=1 to require a prebuilt export, e.g. in CI where the docs job produces it).
/// </summary>
public sealed class DocsSiteFixture : IAsyncLifetime
{
    public const string PathBase = "/bevel";
    private static readonly string[] BuilderSources =
    [
        "docs/Bevel.Docs/Components/Docs/SocialCardBuilder.razor",
        "docs/Bevel.Docs/wwwroot/js/social-card-builder.js",
        "docs/Bevel.Docs/wwwroot/js/social-card-builder-core.js",
        "docs/Bevel.Docs/wwwroot/css/docs-components.css",
    ];

    private WebApplication? _app;

    public string BaseUrl { get; private set; } = "";
    public string SiteDirectory { get; private set; } = "";
    public string BuilderUrl => BaseUrl + "/extensions/bevel-socialcards/builder/";

    public static string RepoRoot { get; } = FindRoot();

    public async ValueTask InitializeAsync()
    {
        if (!BrowserAvailability.ChromiumInstalled && !BrowserAvailability.Required) return; // tests skip; don't build

        SiteDirectory = Path.GetFullPath(Environment.GetEnvironmentVariable("BEVEL_DOCS_SITE")
                                         ?? Path.Combine(RepoRoot, "artifacts", "ui-docs-site"));
        var marker = Path.Combine(SiteDirectory, "extensions", "bevel-socialcards", "builder", "index.html");
        if (NeedsBuild(marker))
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

    private static bool NeedsBuild(string marker)
    {
        if (!File.Exists(marker)) return true;
        var built = File.GetLastWriteTimeUtc(marker);
        return BuilderSources.Any(s => File.GetLastWriteTimeUtc(Path.Combine(RepoRoot, s)) > built);
    }

    private static async Task BuildExportAsync(string output)
    {
        var psi = new ProcessStartInfo("dotnet",
            $"run --project docs/Bevel.Docs -c Release --no-launch-profile -- --bevel-build \"{output}\"")
        { WorkingDirectory = RepoRoot, RedirectStandardOutput = true, RedirectStandardError = true };
        psi.Environment["ASPNETCORE_ENVIRONMENT"] = "Production";
        using var p = Process.Start(psi)!;
        var stdout = p.StandardOutput.ReadToEndAsync();
        var stderr = p.StandardError.ReadToEndAsync();
        await p.WaitForExitAsync();
        if (p.ExitCode != 0)
            throw new InvalidOperationException($"Docs export failed ({p.ExitCode}):\n{await stdout}\n{await stderr}");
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
