using System.Diagnostics;
using Bevel.Ecommerce.UiTests;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace Bevel.Docs.UiTests;

/// <summary>Everything collected for one config: what the builder emitted, what the browser drew, what the engine rendered.</summary>
public sealed class EmittedConfig
{
    public required BuilderConfig Config { get; init; }
    public required string Hash { get; init; }
    public required Dictionary<string, string> Outputs { get; init; }
    public required string RazorFileName { get; init; }
    public required string SrcDoc { get; init; }
    public required byte[] BrowserPng { get; init; }
    public string[] LogLines { get; set; } = [];
    public string? Error { get; set; }
    public byte[]? EnginePng { get; set; }
    /// <summary>The "Download all (.zip)" bytes for this config; the fixture project is built from its contents.</summary>
    public required byte[] Zip { get; init; }
}

public sealed class EmittedSet
{
    public required Dictionary<string, EmittedConfig> Configs { get; init; }
    public required int BuildExitCode { get; init; }
    public required string BuildOutput { get; init; }
    public required string FixtureDirectory { get; init; }
    public required TimeSpan BuildTime { get; init; }
    public required TimeSpan RenderTime { get; init; }
    public required TimeSpan CollectTime { get; init; }
}

/// <summary>
/// Collection fixture, computed once per run on first use: drives the builder through the share hash for every config, writes
/// the emitted files into tests/Bevel.SocialCards.BuilderFixtures/Generated/, builds that project, and renders every config with
/// the real engine. Emit and fidelity tests both read the result.
/// </summary>
public sealed class EmittedFixtureSet : IAsyncLifetime
{
    private DocsSiteFixture site = null!;

    /// <summary>Collection fixtures cannot take other fixtures, so test classes hand over the site fixture.</summary>
    public void Bind(DocsSiteFixture siteFixture) => site ??= siteFixture;

    private static readonly JsonSerializerOptions Relaxed = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private readonly SemaphoreSlim _gate = new(1, 1);
    private EmittedSet? _set;
    private Exception? _failure;

    public static string FixtureProject => Path.Combine(DocsSiteFixture.RepoRoot, "tests", "Bevel.SocialCards.BuilderFixtures");

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    public async Task<EmittedSet> GetAsync()
    {
        await _gate.WaitAsync();
        try
        {
            if (_failure is not null) throw new InvalidOperationException("Emitted fixture set failed earlier: " + _failure.Message, _failure);
            return _set ??= await ComputeAsync();
        }
        catch (Exception ex) when (_failure is null)
        {
            _failure = ex;
            throw;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<EmittedSet> ComputeAsync()
    {
        var sw = Stopwatch.StartNew();
        var configs = await CollectAsync();
        var collect = sw.Elapsed;

        var generated = Path.Combine(FixtureProject, "Generated");
        if (Directory.Exists(generated)) Directory.Delete(generated, true);
        foreach (var c in configs.Values) WriteConfig(generated, c);

        sw.Restart();
        var cfg = AppContext.BaseDirectory.Contains($"{Path.DirectorySeparatorChar}Release{Path.DirectorySeparatorChar}") ? "Release" : "Debug";
        var binDir = Path.Combine(DocsSiteFixture.RepoRoot, "artifacts", "builder-fixtures", "bin");
        var (code, output) = await RunAsync("dotnet", $"build \"{FixtureProject}\" -c {cfg} -o \"{binDir}\" --nologo -v q -clp:NoSummary {Proc.NoBuildServers}");
        var build = sw.Elapsed;

        sw.Restart();
        var outDir = Path.Combine(DocsSiteFixture.RepoRoot, "artifacts", "builder-fixtures", "out");
        if (Directory.Exists(outDir)) Directory.Delete(outDir, true);
        if (code == 0)
        {
            var (runCode, runOutput) = await RunAsync("dotnet", $"\"{Path.Combine(binDir, "BuilderFixtures.dll")}\" \"{generated}\" \"{outDir}\"");
            foreach (var c in configs.Values)
            {
                var log = Path.Combine(outDir, c.Config.Id + ".log");
                var err = Path.Combine(outDir, c.Config.Id + ".error");
                var png = Path.Combine(outDir, c.Config.Id + ".png");
                c.LogLines = File.Exists(log) ? await File.ReadAllLinesAsync(log) : [];
                // Any nonzero runner exit (including Proc's timeout, -1) fails every dependent test, even if a PNG exists:
                // a partial/timed-out run must not be trusted, so the PNG is not loaded either.
                var runnerFailure = runCode != 0 ? "runner exit " + runCode + ": " + runOutput : null;
                var errText = File.Exists(err) ? await File.ReadAllTextAsync(err) : null;
                c.Error = errText is null ? runnerFailure : runnerFailure is null ? errText : errText + "\n" + runnerFailure;
                if (runCode == 0 && File.Exists(png)) c.EnginePng = await File.ReadAllBytesAsync(png);
            }
        }

        return new EmittedSet
        {
            Configs = configs, BuildExitCode = code, BuildOutput = output, FixtureDirectory = FixtureProject,
            BuildTime = build, RenderTime = sw.Elapsed, CollectTime = collect,
        };
    }

    private async Task<Dictionary<string, EmittedConfig>> CollectAsync()
    {
        using var pw = await Playwright.CreateAsync();
        await using var browser = await pw.Chromium.LaunchAsync();
        await using var context = await browser.NewContextAsync(new() { ViewportSize = new() { Width = 1300, Height = 900 } });
        var builder = new BuilderPage(await context.NewPageAsync(), site.BuilderUrl);
        await using var shot = await browser.NewContextAsync(new() { ViewportSize = new() { Width = 1200, Height = 630 }, DeviceScaleFactor = 1 });
        var shotPage = await shot.NewPageAsync();

        var result = new Dictionary<string, EmittedConfig>();
        foreach (var config in BuilderConfigs.All)
        {
            var hash = BuilderPage.EncodeHash(config.Settings);
            await builder.Page.GotoAsync("about:blank");
            await builder.GotoAsync(hash);
            var json = await builder.Page.EvaluateAsync<string>(
                """
                () => {
                  const b = window.socialCardBuilder, e = b.emit(b.getSettings());
                  const o = {};
                  for (const [k, v] of Object.entries(e)) o[k] = v.text;
                  return JSON.stringify({ outputs: o, razorFile: e.razor.fileName, srcdoc: document.querySelector('iframe[title="Social card preview"]').srcdoc });
                }
                """);
            using var doc = JsonDocument.Parse(json);
            var outputs = doc.RootElement.GetProperty("outputs").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString()!);
            // The visible output panels must show exactly what emit() produced.
            foreach (var (key, text) in outputs) Assert.Equal(text, await builder.OutputTextAsync(key));
            var srcdoc = doc.RootElement.GetProperty("srcdoc").GetString()!;

            result[config.Id] = new EmittedConfig
            {
                Config = config, Hash = hash, Outputs = outputs, RazorFileName = doc.RootElement.GetProperty("razorFile").GetString()!,
                Zip = (await builder.DownloadZipAsync()).Bytes, SrcDoc = srcdoc, BrowserPng = await ScreenshotAsync(shotPage, srcdoc),
            };
        }

        return result;
    }

    /// <summary>The preview document alone at 1200x630, 1:1: same-origin page, so /bevel/fonts and /bevel/social-card-builder URLs load.</summary>
    private async Task<byte[]> ScreenshotAsync(IPage page, string srcdoc)
    {
        await page.GotoAsync(site.BaseUrl + "/404.html");
        await page.EvaluateAsync("html => { document.open(); document.write(html); document.close(); }", srcdoc);
        await page.EvaluateAsync(
            """
            async () => {
              const urls = [...document.querySelectorAll('style')].flatMap(s => [...s.textContent.matchAll(/url\("([^"]+\.png)"\)/g)].map(m => m[1]));
              await Promise.all(urls.map(u => new Promise(r => { const i = new Image(); i.onload = i.onerror = r; i.src = u; })));
              await document.fonts.ready;
              await new Promise(r => requestAnimationFrame(() => requestAnimationFrame(r)));
            }
            """);
        return await page.ScreenshotAsync(new() { Type = ScreenshotType.Png, Clip = new() { X = 0, Y = 0, Width = 1200, Height = 630 } });
    }

    private static string Cs(string s) => JsonSerializer.Serialize(s, Relaxed);

    private static void WriteConfig(string generated, EmittedConfig c)
    {
        var id = c.Config.Id;
        var dir = Path.Combine(generated, id);
        Directory.CreateDirectory(Path.Combine(dir, "wwwroot", "cards"));
        // The project files come from the unzipped "Download all" export, so the compile and render tests prove the zip works.
        // The template goes at the config's root (not Components/) only so its generated namespace matches Config.cs.
        using (var zip = new System.IO.Compression.ZipArchive(new MemoryStream(c.Zip)))
        {
            foreach (var entry in zip.Entries)
            {
                var rel = entry.FullName["social-card/".Length..];
                if (rel == "README.md" || rel.StartsWith("licenses/", StringComparison.Ordinal)) continue;
                if (rel.StartsWith("Components/", StringComparison.Ordinal)) rel = rel["Components/".Length..];
                var target = Path.Combine(dir, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                using var input = entry.Open();
                using var output = File.Create(target);
                input.CopyTo(output);
            }
        }

        var data = JsonSerializer.SerializeToElement(c.Config.Settings, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        var posts = "";
        if (c.Outputs["mapping"].Contains("MapSocialCards<Post>", StringComparison.Ordinal))
        {
            var d = data.TryGetProperty("data", out var dd) ? dd : default;
            string Get(string name, string fallback) => d.ValueKind == JsonValueKind.Object && d.TryGetProperty(name, out var v) ? v.GetString()! : fallback;
            var tags = d.ValueKind == JsonValueKind.Object && d.TryGetProperty("tags", out var t) ? t.EnumerateArray().Select(x => Cs(x.GetString()!)) : ["\"Guide\"", "\"Social cards\""];
            var date = Get("date", "2026-12-03").Split('-');
            posts = $"        builder.Services.AddSingleton<IPosts>(new Posts([new Post(\"home\", {Cs(Get("title", "Shipping static sites with ASP.NET Core"))}, " +
                    $"{Cs(Get("description", "Bevel turns Razor components and Markdown into fast, deployable static sites."))}, new DateTimeOffset({int.Parse(date[0])}, {int.Parse(date[1])}, {int.Parse(date[2])}, 0, 0, 0, TimeSpan.Zero), [{string.Join(", ", tags)}])]));\n";
        }

        static string Indent(string text) => string.Join("\n", text.Split('\n').Select(l => l.Length == 0 ? l : "        " + l));
        var cs = new StringBuilder()
            .AppendLine("using Bevel.SocialCards;")
            .AppendLine("using Microsoft.AspNetCore.Builder;")
            .AppendLine("using Microsoft.Extensions.DependencyInjection;")
            .AppendLine($"namespace BuilderFixtures.Generated.{id};")
            .AppendLine("public sealed class Config : IFixtureConfig")
            .AppendLine("{")
            .AppendLine($"    public string Id => \"{id}\";")
            .AppendLine("    public void Configure(WebApplicationBuilder builder)")
            .AppendLine("    {")
            .AppendLine(Indent(c.Outputs["program"]))
            .Append(posts)
            .AppendLine("    }")
            .AppendLine("    public void Map(WebApplication app)")
            .AppendLine("    {")
            .AppendLine(Indent(c.Outputs["mapping"]))
            .AppendLine("    }")
            .AppendLine("}");
        File.WriteAllText(Path.Combine(dir, "Config.cs"), cs.ToString());
    }

    private static async Task<(int Code, string Output)> RunAsync(string file, string args)
    {
        var r = await Proc.TryRunAsync(file, args, DocsSiteFixture.RepoRoot, new());
        return (r.ExitCode, r.Output);
    }
}
