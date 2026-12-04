using System.IO.Compression;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Bevel.Pagefind.Tests;

/// <summary>Real export + real Pagefind binary. Skipped unless BEVEL_PAGEFIND_INTEGRATION=1 (needs network for the first download).</summary>
public sealed class PagefindIntegrationTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "bevel-pagefind-it-" + Guid.NewGuid().ToString("N"));

    private static void RequireOptIn() =>
        Assert.SkipUnless(Environment.GetEnvironmentVariable("BEVEL_PAGEFIND_INTEGRATION") == "1", "set BEVEL_PAGEFIND_INTEGRATION=1");

    private WebApplication Build(string out_, Action<BevelPagefindOptions>? configure = null)
    {
        Directory.CreateDirectory(_root);
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = _root, EnvironmentName = "Development" });
        builder.Services.AddBevel(o => { o.ExportOnStart = true; o.ExportOutputPath = out_; o.PathBase = "/sub"; });
        builder.Services.AddBevelPagefind(o =>
        {
            o.CacheDirectory = Environment.GetEnvironmentVariable("BEVEL_PAGEFIND_CACHE") ?? Path.Combine(Path.GetTempPath(), "bevel-pagefind-it-cache");
            configure?.Invoke(o);
        });
        var app = builder.Build();
        app.MapStatic<ZebraPage>("/");
        app.MapStatic<AboutPage>("/page");
        return app;
    }

    private sealed class ZebraPage : ComponentBase
    {
        protected override void BuildRenderTree(RenderTreeBuilder b) => Render(b, "Home", "Welcome to the zebrafish homepage");
        internal static void Render(RenderTreeBuilder b, string title, string body)
        {
            b.OpenElement(0, "html"); b.AddAttribute(1, "lang", "en");
            b.OpenElement(2, "head"); b.OpenElement(3, "title"); b.AddContent(4, title); b.CloseElement(); b.CloseElement();
            b.OpenElement(5, "body"); b.OpenElement(6, "main"); b.OpenElement(7, "h1"); b.AddContent(8, title); b.CloseElement();
            b.OpenElement(9, "p"); b.AddContent(10, body); b.CloseElement(); b.CloseElement(); b.CloseElement(); b.CloseElement();
        }
    }

    private sealed class AboutPage : ComponentBase
    {
        protected override void BuildRenderTree(RenderTreeBuilder b) => ZebraPage.Render(b, "About", "All about the quokka project");
    }

    public void Dispose()
    {
        try { if (Directory.Exists(_root)) Directory.Delete(_root, true); } catch { /* best effort */ }
    }

    [Fact]
    public async Task Exports_index_dev_copy_and_fragment_urls_for_a_PathBase()
    {
        RequireOptIn();
        var outDir = Path.Combine(_root, "out");
        await using (var app = Build(outDir))
            await app.RunAsync().WaitAsync(TimeSpan.FromMinutes(3), TestContext.Current.CancellationToken);

        foreach (var f in new[] { "pagefind.js", "pagefind-entry.json", "pagefind-component-ui.js" })
            Assert.True(File.Exists(Path.Combine(outDir, "pagefind", f)), f);

        var dev = Path.Combine(_root, "obj", "bevel", "pagefind-dev");
        Assert.True(File.Exists(Path.Combine(dev, "pagefind.js")));
        Assert.True(File.Exists(dev + ".json"), "sibling metadata");

        // Fragments are gzip("pagefind_dcd" + json). The indexed url must NOT contain the PathBase; the Component UI's
        // base-url ("/sub/") is prepended to it.
        var fragments = Directory.GetFiles(Path.Combine(outDir, "pagefind", "fragment"));
        Assert.NotEmpty(fragments);
        var urls = new List<string>();
        foreach (var fr in fragments)
        {
            await using var gz = new GZipStream(File.OpenRead(fr), CompressionMode.Decompress);
            using var ms = new MemoryStream();
            await gz.CopyToAsync(ms, TestContext.Current.CancellationToken);
            var text = Encoding.UTF8.GetString(ms.ToArray());
            Assert.StartsWith("pagefind_dcd", text);
            using var doc = System.Text.Json.JsonDocument.Parse(text["pagefind_dcd".Length..]);
            urls.Add(doc.RootElement.GetProperty("url").GetString()!);
        }
        TestContext.Current.SendDiagnosticMessage("fragment urls: " + string.Join(", ", urls));
        Assert.Contains("/page/", urls);
        Assert.Contains("/", urls);
        Assert.All(urls, u => Assert.DoesNotContain("/sub", u));
    }

    [Fact]
    public async Task Bogus_flag_fails_export_with_BEVEL114()
    {
        RequireOptIn();
        await using var app = Build(Path.Combine(_root, "out"), o => o.AdditionalArguments.Add("--definitely-not-a-flag"));
        var previous = Environment.ExitCode;
        try
        {
            var ex = await Record.ExceptionAsync(() => app.RunAsync().WaitAsync(TimeSpan.FromMinutes(3), TestContext.Current.CancellationToken));
            Assert.True(Environment.ExitCode != 0 || ex is not null, "export must fail");
            if (ex is not null) Assert.Contains("BEVEL114", ex.ToString());
        }
        finally { Environment.ExitCode = previous; }
    }
}
