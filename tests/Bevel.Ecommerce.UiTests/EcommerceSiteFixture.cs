using System.Diagnostics;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging;

namespace Bevel.Ecommerce.UiTests;

/// <summary>
/// Builds samples/Bevel.Ecommerce (Release), exports it with BEVEL_PATH_BASE=/shop-demo and Pagefind ENABLED (real pinned binary: needs network or a warm BEVEL_PAGEFIND_CACHE) into its own
/// artifacts/ecommerce-test-site (deleted first, so every run is deterministic and isolated), and serves it with Kestrel under
/// /shop-demo on a random port. Env: BEVEL_ECOMMERCE_NO_BUILD=1 skips `dotnet build` (uses the existing bin);
/// BEVEL_ECOMMERCE_SITE=dir uses a prebuilt export that was made with BEVEL_PATH_BASE=/shop-demo.
/// </summary>
public sealed class EcommerceSiteFixture : IAsyncLifetime
{
    public const string PathBase = "/shop-demo";
    public const string SiteOrigin = "https://bevel-and-bottle.example";
    public static readonly string[] Slugs =
        ["vesper-rose-capsules", "glasshouse-capsules", "golden-hour-softgels", "amber-reserve-softgels", "fieldwood-capsules", "cedar-grain-capsules"];
    public static readonly string[] CategorySlugs = ["everyday-capsules", "softgels", "botanicals"];

    public static string RepoRoot { get; } = FindRoot();
    public static string SampleDir => Path.Combine(RepoRoot, "samples", "Bevel.Ecommerce");

    private WebApplication? _app;

    public string Origin { get; private set; } = "";
    public string BaseUrl => Origin + PathBase;
    public string SiteDirectory { get; private set; } = "";
    public string Url(string path) => BaseUrl + path;

    public async ValueTask InitializeAsync()
    {
        var prebuilt = Environment.GetEnvironmentVariable("BEVEL_ECOMMERCE_SITE");
        if (!string.IsNullOrEmpty(prebuilt)) SiteDirectory = Path.GetFullPath(prebuilt);
        else
        {
            SiteDirectory = Path.Combine(RepoRoot, "artifacts", "ecommerce-test-site");
            if (Environment.GetEnvironmentVariable("BEVEL_ECOMMERCE_NO_BUILD") != "1")
                await Proc.RunAsync("dotnet", "build samples/Bevel.Ecommerce -c Release", RepoRoot, new());
            if (Directory.Exists(SiteDirectory)) Directory.Delete(SiteDirectory, true);
            await ExportAsync(SampleDir, "Bevel.Ecommerce.csproj", SiteDirectory, PathBase, pagefind: true);
        }
        if (!File.Exists(Path.Combine(SiteDirectory, "catalog.json")))
            throw new InvalidOperationException($"Export missing catalog.json: {SiteDirectory}");

        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        _app = builder.Build();
        _app.Use(async (ctx, next) => // like a project site on GitHub Pages: nothing is served outside /shop-demo
        {
            if (!ctx.Request.Path.StartsWithSegments(PathBase)) { ctx.Response.StatusCode = 404; return; }
            await next();
        });
        _app.UsePathBase(PathBase);
        var files = new PhysicalFileProvider(SiteDirectory);
        _app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = files });
        _app.UseStaticFiles(new StaticFileOptions { FileProvider = files, ServeUnknownFileTypes = true });
        _app.Run(async ctx => // like GitHub Pages: unknown paths get 404.html with status 404
        {
            ctx.Response.StatusCode = 404;
            ctx.Response.ContentType = "text/html; charset=utf-8";
            var nf = Path.Combine(SiteDirectory, "404.html");
            if (File.Exists(nf)) await ctx.Response.SendFileAsync(nf);
        });
        await _app.StartAsync();
        Origin = _app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!
            .Addresses.First().Replace("[::1]", "127.0.0.1");
    }

    public async ValueTask DisposeAsync()
    {
        if (_app is not null) await _app.DisposeAsync();
    }

    /// <summary>Runs the already-built Release sample (cwd = project dir) as a static export into <paramref name="output"/>.</summary>
    public static async Task ExportAsync(string projectDir, string projectFile, string output, string pathBase, bool pagefind = false)
    {
        var env = new Dictionary<string, string>
        {
            ["BEVEL_PATH_BASE"] = pathBase,
            ["Pagefind__Enabled"] = pagefind ? "true" : "false",
            ["ASPNETCORE_ENVIRONMENT"] = "Production",
        };
        await Proc.RunAsync("dotnet",
            $"run --project \"{Path.Combine(projectDir, projectFile)}\" -c Release --no-build --no-launch-profile -- --bevel-build \"{output}\"",
            projectDir, env);
    }

    private static string FindRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Bevel.slnx"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Bevel.slnx not found above " + AppContext.BaseDirectory);
    }
}

public sealed record ProcResult(int ExitCode, string Output);

public static class Proc
{
    /// <summary>Throws on a non-zero exit code.</summary>
    public static async Task<ProcResult> RunAsync(string file, string args, string cwd, Dictionary<string, string> env)
    {
        var r = await TryRunAsync(file, args, cwd, env);
        if (r.ExitCode != 0) throw new InvalidOperationException($"`{file} {args}` failed ({r.ExitCode}):\n{r.Output}");
        return r;
    }

    public static async Task<ProcResult> TryRunAsync(string file, string args, string cwd, Dictionary<string, string> env)
    {
        var psi = new ProcessStartInfo(file, args) { WorkingDirectory = cwd, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var (k, v) in env) psi.Environment[k] = v;
        using var p = Process.Start(psi)!;
        var o = p.StandardOutput.ReadToEndAsync();
        var e = p.StandardError.ReadToEndAsync();
        await p.WaitForExitAsync();
        return new ProcResult(p.ExitCode, await o + await e);
    }
}

[CollectionDefinition(Name)]
public sealed class EcommerceSiteCollection : ICollectionFixture<EcommerceSiteFixture>
{
    public const string Name = "ecommerce-site";
}
