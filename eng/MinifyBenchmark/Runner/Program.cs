// Bevel.Minify benchmark runner.
//   dotnet run --project eng/MinifyBenchmark/Runner -c Release
// 1. exports the Prism sample site in 3 modes (before, assets, bundled) to artifacts/minify-benchmark/<mode>
// 2. measures raw / gzip / brotli bytes of every exported file
// 3. serves each export from an embedded Kestrel (HTTP/1.1, gzip, Cache-Control: no-store) and loads "/" in Playwright
//    Chromium with CDP network throttling (Fast 3G, Regular 4G): 1 warmup + 7 cold-cache runs, medians reported
// 4. writes artifacts/minify-benchmark/results.json
using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Playwright;

var repo = FindRepoRoot();
var outRoot = Path.Combine(repo, "artifacts", "minify-benchmark");
if (Directory.Exists(outRoot)) Directory.Delete(outRoot, true);
Directory.CreateDirectory(outRoot);

string[] modes = ["before", "assets", "bundled"];
var profiles = new[]
{
    new Profile("fast3g", "Fast 3G", 150, 1638400 / 8, 768000 / 8),
    new Profile("regular4g", "Regular 4G", 50, 4000000 / 8, 1500000 / 8)
};
const int Warmups = 1, Runs = 7;
var jsonOptions = new JsonSerializerOptions { WriteIndented = true };

// ---- 1. export -------------------------------------------------------------------------------------------------
var siteDll = FindSiteDll(repo);
var exportLogs = new Dictionary<string, object>();
foreach (var mode in modes)
{
    var dir = Path.Combine(outRoot, mode);
    var psi = new ProcessStartInfo("dotnet", $"\"{siteDll}\"")
    {
        RedirectStandardOutput = true, RedirectStandardError = true,
        WorkingDirectory = Path.Combine(repo, "eng", "MinifyBenchmark", "Site")
    };
    psi.Environment["MINIFY_BENCH_MODE"] = mode;
    psi.Environment["MINIFY_BENCH_OUT"] = dir;
    using var proc = Process.Start(psi)!;
    var stdout = await proc.StandardOutput.ReadToEndAsync();
    var stderr = await proc.StandardError.ReadToEndAsync();
    await proc.WaitForExitAsync();
    var lines = (stdout + stderr).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    var problems = lines.Where(l => l.Contains("BEVEL1", StringComparison.Ordinal) || l.Contains("warn", StringComparison.OrdinalIgnoreCase)
                                    || l.Contains("fail", StringComparison.OrdinalIgnoreCase) || l.Contains("error", StringComparison.OrdinalIgnoreCase)).ToArray();
    if (proc.ExitCode != 0 || problems.Length > 0)
        throw new InvalidOperationException($"Export of '{mode}' failed (exit {proc.ExitCode}):\n{string.Join('\n', lines.Take(30))}");
    exportLogs[mode] = new { exitCode = proc.ExitCode, minifyWarningsOrErrors = 0, output = lines };
    Console.WriteLine(lines.Last());
}

// ---- 2. file sizes ---------------------------------------------------------------------------------------------
var sizes = new Dictionary<string, object>();
var sizeModels = new Dictionary<string, SizeSet>();
foreach (var mode in modes)
{
    var dir = Path.Combine(outRoot, mode);
    var files = Directory.GetFiles(dir, "*", SearchOption.AllDirectories)
        .Where(f => !Path.GetFileName(f).StartsWith('.'))
        .Select(f => Path.GetRelativePath(dir, f).Replace('\\', '/'))
        .OrderBy(f => f, StringComparer.Ordinal).ToArray();
    var rows = files.Select(rel =>
    {
        var bytes = File.ReadAllBytes(Path.Combine(dir, rel));
        return new FileSize("/" + rel, Kind(rel), bytes.Length, Gzip(bytes).Length, Brotli(bytes).Length, BrotliMax(bytes));
    }).ToList();
    var set = new SizeSet(rows);
    sizeModels[mode] = set;
    sizes[mode] = set.ToJson();
}

// ---- 3. Playwright ---------------------------------------------------------------------------------------------
using var playwright = await Playwright.CreateAsync();
await using var browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions { Headless = true });
Console.WriteLine($"Chromium {browser.Version}");

var perfResults = new Dictionary<string, Dictionary<string, object>>();
var waterfalls = new Dictionary<string, object>();
var verification = new Dictionary<string, object>();

foreach (var mode in modes)
{
    var root = Path.Combine(outRoot, mode);
    await using var server = await StaticServer.StartAsync(root, gzip: true);
    perfResults[mode] = new Dictionary<string, object>();

    verification[mode] = await VerifyAsync(browser, server.BaseUrl);

    foreach (var profile in profiles)
    {
        var samples = new List<Sample>();
        for (var i = 0; i < Warmups + Runs; i++)
        {
            var sample = await MeasureAsync(browser, server.BaseUrl, profile);
            if (i >= Warmups) samples.Add(sample);
        }
        var metrics = new Dictionary<string, object>();
        foreach (var (name, selector) in Sample.Metrics)
        {
            var values = samples.Select(selector).OrderBy(v => v).ToArray();
            metrics[name] = new { median = Median(values), min = values[0], max = values[^1] };
        }
        var medianLoad = Median(samples.Select(s => s.LoadMs).OrderBy(v => v).ToArray());
        var medianRun = samples.OrderBy(s => Math.Abs(s.LoadMs - medianLoad)).First();
        perfResults[mode][profile.Key] = new
        {
            profile.Label, profile.LatencyMs, downloadKbps = profile.DownloadBytesPerSec * 8 / 1000.0, uploadKbps = profile.UploadBytesPerSec * 8 / 1000.0,
            warmups = Warmups, runs = Runs, metrics,
            rawRuns = samples.Select(s => s.ToJson()).ToArray()
        };
        if (profile.Key == "fast3g") waterfalls[mode] = new { basedOnRunWithLoadMs = medianRun.LoadMs, resources = medianRun.Waterfall };
        Console.WriteLine($"{mode,-8} {profile.Label,-10} median load {medianLoad,7:F0} ms  fcp {Median(samples.Select(s => s.FcpMs).OrderBy(v => v).ToArray()),6:F0}  lcp {Median(samples.Select(s => s.LcpMs).OrderBy(v => v).ToArray()),6:F0}  req {samples[0].Requests}  transfer {Median(samples.Select(s => (double)s.TransferBytes).OrderBy(v => v).ToArray()):F0}");
    }
}

// ---- 4. excerpts + results ---------------------------------------------------------------------------------------
var excerpts = new
{
    html = Excerpt("HTML: inline theme bootstrap script in <head> (index.html)", sizeModels, outRoot, "index.html", "<script>", "</script>", "<script>", "</script>"),
    css = Excerpt("CSS: .btn--primary rules (css/components.css)", sizeModels, outRoot, "css/components.css", ".btn--primary {", ".btn--primary:active {", ".btn--primary{", ".btn--primary:active{", cssRule: true),
    js = Excerpt("JS: safe storage helper (js/theme.js)", sizeModels, outRoot, "js/theme.js", "var storage = {", "\n  };", null, null, jsStorage: true)
};

var results = new
{
    generatedUtc = DateTime.UtcNow,
    chromium = browser.Version,
    machine = new { os = System.Runtime.InteropServices.RuntimeInformation.OSDescription, cpus = Environment.ProcessorCount, dotnet = Environment.Version.ToString() },
    server = "Kestrel HTTP/1.1 on 127.0.0.1, gzip (CompressionLevel.Optimal) when Accept-Encoding: gzip, Cache-Control: no-store",
    exports = exportLogs, sizes, verification, playwright = perfResults, waterfall = waterfalls, excerpts
};
await File.WriteAllTextAsync(Path.Combine(outRoot, "results.json"), JsonSerializer.Serialize(results, jsonOptions));
Console.WriteLine($"Wrote {Path.Combine(outRoot, "results.json")}");

// ======================================================================================================================
static string Kind(string rel) => Path.GetExtension(rel) switch { ".html" => "html", ".css" => "css", ".js" => "js", _ => "other" };

static byte[] Gzip(byte[] data)
{
    using var ms = new MemoryStream();
    using (var gz = new GZipStream(ms, CompressionLevel.Optimal, leaveOpen: true)) gz.Write(data);
    return ms.ToArray();
}

static long BrotliMax(byte[] data)
{
    var buf = new byte[System.IO.Compression.BrotliEncoder.GetMaxCompressedLength(data.Length)];
    return System.IO.Compression.BrotliEncoder.TryCompress(data, buf, out var n, 11, 22) ? n : -1;
}

static byte[] Brotli(byte[] data)
{
    using var ms = new MemoryStream();
    using (var br = new BrotliStream(ms, CompressionLevel.Optimal, leaveOpen: true)) br.Write(data);
    return ms.ToArray();
}

static double Median(double[] sorted) => sorted.Length % 2 == 1 ? sorted[sorted.Length / 2] : (sorted[sorted.Length / 2 - 1] + sorted[sorted.Length / 2]) / 2;

static string FindRepoRoot()
{
    for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
        if (File.Exists(Path.Combine(d.FullName, "Bevel.slnx"))) return d.FullName;
    throw new InvalidOperationException("Bevel.slnx not found above " + AppContext.BaseDirectory);
}

static string FindSiteDll(string repo)
{
    var bin = Path.Combine(repo, "eng", "MinifyBenchmark", "Site", "bin");
    var dll = Directory.GetFiles(bin, "MinifyBenchmark.Site.dll", SearchOption.AllDirectories)
        .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}ref{Path.DirectorySeparatorChar}"))
        .OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
    return dll ?? throw new FileNotFoundException("Build the Site project first (the Runner project reference does this).");
}

static object Excerpt(string title, Dictionary<string, SizeSet> sizes, string outRoot, string rel, string beforeStart, string beforeEnd,
    string? afterStart, string? afterEnd, bool cssRule = false, bool jsStorage = false)
{
    var before = File.ReadAllText(Path.Combine(outRoot, "before", rel));
    var after = File.ReadAllText(Path.Combine(outRoot, "assets", rel));
    var b = Slice(before, beforeStart, beforeEnd, endIsRule: cssRule);
    string a;
    if (jsStorage)
    {
        var idx = after.IndexOf("localStorage.getItem(", StringComparison.Ordinal);
        var s = after.LastIndexOf("{get:function", idx, StringComparison.Ordinal);
        var e = after.IndexOf("}}}", after.IndexOf("remove:function", s, StringComparison.Ordinal), StringComparison.Ordinal) + 3;
        a = after[s..e];
        b = before[before.IndexOf(beforeStart, StringComparison.Ordinal)..];
        b = b[..(b.IndexOf(beforeEnd, StringComparison.Ordinal) + beforeEnd.Length)];
    }
    else a = Slice(after, afterStart!, afterEnd!, endIsRule: cssRule);
    return new
    {
        title, file = "/" + rel,
        before = b, after = a,
        beforeChars = b.Length, afterChars = a.Length,
        beforeBytes = Encoding.UTF8.GetByteCount(b), afterBytes = Encoding.UTF8.GetByteCount(a),
        savedPercent = Math.Round(100.0 * (1 - (double)Encoding.UTF8.GetByteCount(a) / Encoding.UTF8.GetByteCount(b)), 1)
    };
}

static string Slice(string text, string start, string end, bool endIsRule)
{
    var s = text.IndexOf(start, StringComparison.Ordinal);
    if (s < 0) throw new InvalidOperationException($"Excerpt start '{start}' not found.");
    var e = text.IndexOf(end, s, StringComparison.Ordinal);
    if (e < 0) throw new InvalidOperationException($"Excerpt end '{end}' not found.");
    e = endIsRule ? text.IndexOf('}', e) + 1 : e + end.Length;
    return text[s..e];
}

static async Task<object> VerifyAsync(IBrowser browser, string baseUrl)
{
    await using var context = await browser.NewContextAsync(new BrowserNewContextOptions { ViewportSize = new ViewportSize { Width = 1280, Height = 900 } });
    var page = await context.NewPageAsync();
    var consoleErrors = new List<string>();
    var pageErrors = new List<string>();
    var failures = new List<string>();
    page.Console += (_, m) => { if (m.Type is "error" or "warning") consoleErrors.Add($"{m.Type}: {m.Text}"); };
    page.PageError += (_, e) => pageErrors.Add(e);
    page.RequestFailed += (_, r) => failures.Add($"failed {r.Url}");
    page.Response += (_, r) => { if (r.Status >= 400) failures.Add($"{r.Status} {r.Url}"); };

    await page.GotoAsync(baseUrl + "/", new PageGotoOptions { WaitUntil = WaitUntilState.Load });
    await page.WaitForSelectorAsync("html[data-components=ready]", new PageWaitForSelectorOptions { Timeout = 5000 });
    var checks = new Dictionary<string, bool>();

    await page.ClickAsync("[data-theme-toggle]");
    checks["themeToggleSetsDataTheme"] = await page.EvaluateAsync<bool>("() => ['light','dark'].includes(document.documentElement.getAttribute('data-theme'))");
    await page.ClickAsync("#tab-db");
    checks["tabSwitchShowsPanel"] = await page.EvaluateAsync<bool>("() => !document.getElementById('tab-db-panel').hidden && document.getElementById('tab-edge-panel').hidden");
    await page.ClickAsync("#faq-lock-trigger");
    checks["accordionExpands"] = await page.EvaluateAsync<bool>("() => document.getElementById('faq-lock-trigger').getAttribute('aria-expanded') === 'true' && !document.getElementById('faq-lock-panel').hidden");
    await page.ClickAsync("[data-billing-option=yearly]");
    checks["billingSwitchesPrice"] = await page.EvaluateAsync<bool>("() => document.querySelector('[data-price-monthly=\"24\"]').textContent === '$19'");
    await page.ClickAsync("[data-search-open]");
    await page.FillAsync(".search-dialog__input", "postgres");
    checks["searchDialogShowsResults"] = await page.EvaluateAsync<bool>("() => !document.querySelector('.search-dialog').hidden && document.querySelectorAll('.search-results__item').length > 0");
    await page.Keyboard.PressAsync("Escape");
    checks["telemetryActive"] = await page.EvaluateAsync<bool>("() => !!(window.Prism && window.Prism.telemetry && window.Prism.telemetry.enabled)");

    // The same visible page in every mode: compare rendered text and structure. Reset theme state first.
    await page.EvaluateAsync("() => { localStorage.clear(); document.documentElement.removeAttribute('data-theme'); }");
    await page.ReloadAsync(new PageReloadOptions { WaitUntil = WaitUntilState.Load });
    await page.WaitForSelectorAsync("html[data-components=ready]");
    var fingerprint = await page.EvaluateAsync<string>("() => document.body.innerText + '|' + document.querySelectorAll('body *:not(script)').length + '|' + document.body.scrollHeight");
    var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(fingerprint)))[..16];
    var scrollHeight = await page.EvaluateAsync<int>("() => document.body.scrollHeight");

    return new
    {
        consoleErrors = consoleErrors.Count, pageErrors = pageErrors.Count, failedOrHttpErrorRequests = failures.Count,
        details = consoleErrors.Concat(pageErrors).Concat(failures).ToArray(),
        interactions = checks, allInteractionsPass = checks.Values.All(v => v),
        visiblePageFingerprint = hash, bodyScrollHeight = scrollHeight
    };
}

static async Task<Sample> MeasureAsync(IBrowser browser, string baseUrl, Profile profile)
{
    await using var context = await browser.NewContextAsync(new BrowserNewContextOptions { ViewportSize = new ViewportSize { Width = 1280, Height = 800 } });
    await context.AddInitScriptAsync("""
        window.__lcp = 0;
        try {
          new PerformanceObserver(function (list) {
            list.getEntries().forEach(function (e) { window.__lcp = e.renderTime || e.loadTime || e.startTime; });
          }).observe({ type: 'largest-contentful-paint', buffered: true });
        } catch (e) {}
        """);
    var page = await context.NewPageAsync();
    var cdp = await context.NewCDPSessionAsync(page);
    var requests = 0;
    var consoleErrors = 0;
    page.Request += (_, _) => requests++;
    page.Console += (_, m) => { if (m.Type == "error") consoleErrors++; };
    page.PageError += (_, _) => consoleErrors++;

    await cdp.SendAsync("Network.enable");
    await cdp.SendAsync("Network.setCacheDisabled", new Dictionary<string, object> { ["cacheDisabled"] = true });
    await cdp.SendAsync("Network.emulateNetworkConditions", new Dictionary<string, object>
    {
        ["offline"] = false, ["latency"] = profile.LatencyMs,
        ["downloadThroughput"] = profile.DownloadBytesPerSec, ["uploadThroughput"] = profile.UploadBytesPerSec
    });
    await cdp.SendAsync("Performance.enable");

    await page.GotoAsync(baseUrl + "/", new PageGotoOptions { WaitUntil = WaitUntilState.Load, Timeout = 120_000 });
    await page.WaitForTimeoutAsync(800); // let paint / LCP entries settle

    var perf = await page.EvaluateAsync<JsonElement>("""
        () => {
          const nav = performance.getEntriesByType('navigation')[0];
          const res = performance.getEntriesByType('resource');
          const fcp = performance.getEntriesByName('first-contentful-paint')[0];
          const r1 = v => Math.round(v * 10) / 10;
          const rows = [nav].concat(res).map(e => ({
            url: e.name, type: e.entryType === 'navigation' ? 'document' : e.initiatorType,
            startTimeMs: r1(e.startTime), responseStartMs: r1(e.responseStart), responseEndMs: r1(e.responseEnd),
            transferSize: e.transferSize, decodedBodySize: e.decodedBodySize
          }));
          return {
            ttfb: nav.responseStart, dcl: nav.domContentLoadedEventEnd, load: nav.loadEventEnd,
            fcp: fcp ? fcp.startTime : 0, lcp: window.__lcp, rows
          };
        }
        """);
    var metrics = await cdp.SendAsync("Performance.getMetrics");
    double scriptSec = 0;
    foreach (var m in metrics!.Value.GetProperty("metrics").EnumerateArray())
        if (m.GetProperty("name").GetString() == "ScriptDuration") scriptSec = m.GetProperty("value").GetDouble();

    var rowsJson = perf.GetProperty("rows");
    var waterfall = rowsJson.EnumerateArray().Select(r => new WaterfallRow(
        r.GetProperty("url").GetString()!.Replace(baseUrl, ""), r.GetProperty("type").GetString()!,
        r.GetProperty("startTimeMs").GetDouble(), r.GetProperty("responseStartMs").GetDouble(), r.GetProperty("responseEndMs").GetDouble(),
        r.GetProperty("transferSize").GetInt64(), r.GetProperty("decodedBodySize").GetInt64())).ToList();

    return new Sample(requests, waterfall.Sum(w => w.TransferSize), waterfall.Sum(w => w.DecodedBodySize),
        perf.GetProperty("ttfb").GetDouble(), perf.GetProperty("fcp").GetDouble(), perf.GetProperty("lcp").GetDouble(),
        perf.GetProperty("dcl").GetDouble(), perf.GetProperty("load").GetDouble(), scriptSec * 1000, consoleErrors, waterfall);
}

record Profile(string Key, string Label, int LatencyMs, int DownloadBytesPerSec, int UploadBytesPerSec);
record WaterfallRow(string Url, string Type, double StartTimeMs, double ResponseStartMs, double ResponseEndMs, long TransferSize, long DecodedBodySize);

record Sample(int Requests, long TransferBytes, long DecodedBytes, double TtfbMs, double FcpMs, double LcpMs, double DclMs, double LoadMs,
    double ScriptDurationMs, int ConsoleErrors, List<WaterfallRow> Waterfall)
{
    public static readonly (string Name, Func<Sample, double> Select)[] Metrics =
    [
        ("requests", s => s.Requests), ("transferBytes", s => s.TransferBytes), ("decodedBytes", s => s.DecodedBytes),
        ("ttfbMs", s => s.TtfbMs), ("fcpMs", s => s.FcpMs), ("lcpMs", s => s.LcpMs), ("dclMs", s => s.DclMs),
        ("loadMs", s => s.LoadMs), ("scriptDurationMs", s => s.ScriptDurationMs), ("consoleAndPageErrors", s => s.ConsoleErrors)
    ];

    public object ToJson() => new
    {
        requests = Requests, transferBytes = TransferBytes, decodedBytes = DecodedBytes, ttfbMs = Math.Round(TtfbMs, 1), fcpMs = Math.Round(FcpMs, 1),
        lcpMs = Math.Round(LcpMs, 1), dclMs = Math.Round(DclMs, 1), loadMs = Math.Round(LoadMs, 1), scriptDurationMs = Math.Round(ScriptDurationMs, 1),
        consoleAndPageErrors = ConsoleErrors
    };
}

record FileSize(string Path, string Kind, long Raw, long Gzip, long Brotli, long BrotliQ11);

record SizeSet(List<FileSize> Files)
{
    private static object Sum(IEnumerable<FileSize> files)
    {
        var list = files.ToList();
        return new { files = list.Count, raw = list.Sum(f => f.Raw), gzip = list.Sum(f => f.Gzip), brotli = list.Sum(f => f.Brotli), brotliQ11 = list.Sum(f => f.BrotliQ11) };
    }

    public object ToJson() => new
    {
        files = Files,
        // What the browser downloads for "/": the landing page plus every stylesheet and script it references.
        landingPageLoad = Sum(Files.Where(f => f.Path == "/index.html" || f.Kind is "css" or "js")),
        landingHtml = Sum(Files.Where(f => f.Path == "/index.html")),
        allHtmlPages = Sum(Files.Where(f => f.Kind == "html")),
        css = Sum(Files.Where(f => f.Kind == "css")),
        js = Sum(Files.Where(f => f.Kind == "js")),
        total = Sum(Files)
    };
}

sealed class StaticServer : IAsyncDisposable
{
    private readonly WebApplication _app;
    public string BaseUrl { get; }

    private StaticServer(WebApplication app, string baseUrl) => (_app, BaseUrl) = (app, baseUrl);

    public static async Task<StaticServer> StartAsync(string root, bool gzip)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(k => k.Listen(System.Net.IPAddress.Loopback, 0, o => o.Protocols = HttpProtocols.Http1));
        var app = builder.Build();
        var cache = new Dictionary<string, byte[]>();
        var types = new Dictionary<string, string>
        {
            [".html"] = "text/html; charset=utf-8", [".css"] = "text/css; charset=utf-8", [".js"] = "text/javascript; charset=utf-8", [".json"] = "application/json"
        };
        app.Run(async ctx =>
        {
            var path = Uri.UnescapeDataString(ctx.Request.Path.Value ?? "/");
            if (path.EndsWith('/')) path += "index.html";
            var file = Path.GetFullPath(Path.Combine(root, path.TrimStart('/')));
            if (!file.StartsWith(root, StringComparison.Ordinal) || !File.Exists(file))
            {
                ctx.Response.StatusCode = 404;
                ctx.Response.Headers.CacheControl = "no-store";
                return;
            }
            var bytes = await File.ReadAllBytesAsync(file);
            ctx.Response.Headers.CacheControl = "no-store";
            ctx.Response.ContentType = types.GetValueOrDefault(Path.GetExtension(file), "application/octet-stream");
            if (gzip && ctx.Request.Headers.AcceptEncoding.ToString().Contains("gzip", StringComparison.OrdinalIgnoreCase))
            {
                lock (cache) if (!cache.TryGetValue(file, out var gz)) cache[file] = gz = Compress(bytes);
                ctx.Response.Headers.ContentEncoding = "gzip";
                ctx.Response.Headers.Vary = "Accept-Encoding";
                bytes = cache[file];
            }
            ctx.Response.ContentLength = bytes.Length;
            await ctx.Response.Body.WriteAsync(bytes);
        });
        await app.StartAsync();
        return new StaticServer(app, app.Urls.First().TrimEnd('/'));
    }

    private static byte[] Compress(byte[] data)
    {
        using var ms = new MemoryStream();
        using (var gz = new GZipStream(ms, CompressionLevel.Optimal, leaveOpen: true)) gz.Write(data);
        return ms.ToArray();
    }

    public async ValueTask DisposeAsync()
    {
        await _app.StopAsync();
        await _app.DisposeAsync();
    }
}
