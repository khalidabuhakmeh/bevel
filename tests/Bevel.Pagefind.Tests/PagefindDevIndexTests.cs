using Bevel;
using Bevel.Pagefind.Internal;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Bevel.Pagefind.Tests;

public sealed class PagefindDevIndexTests : IDisposable
{
    private readonly string _root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "pfdev-" + Guid.NewGuid().ToString("N"))).FullName;

    public void Dispose() { try { Directory.Delete(_root, true); } catch { } }

    private string Dev => Path.Combine(_root, "obj", "bevel", "pagefind-dev");

    private sealed class Env(string root, string environment) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environment;
        public string ApplicationName { get; set; } = "t";
        public string ContentRootPath { get; set; } = root;
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = null!;
    }

    private sealed class ListLogger : ILoggerProvider, ILogger
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = new();
        public ILogger CreateLogger(string c) => this;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel l) => true;
        public void Log<TState>(LogLevel l, EventId e, TState s, Exception? x, Func<TState, Exception?, string> f) { lock (Entries) Entries.Add((l, f(s, x))); }
        public void Dispose() { }
    }

    private void WriteBundle(string dir)
    {
        Directory.CreateDirectory(Path.Combine(dir, "fragment"));
        File.WriteAllText(Path.Combine(dir, "pagefind.js"), "js");
        File.WriteAllText(Path.Combine(dir, "pagefind-ui.css"), "css");
        File.WriteAllText(Path.Combine(dir, "pagefind-entry.json"), "{}");
        File.WriteAllText(Path.Combine(dir, "pagefind.en_x.pf_meta"), "m");
        File.WriteAllText(Path.Combine(dir, "wasm.en.pagefind"), "w");
        File.WriteAllText(Path.Combine(dir, "wasm.unknown.wasm"), "w");
        File.WriteAllText(Path.Combine(dir, "fragment", "a.pf_fragment"), "f");
        File.WriteAllText(Path.Combine(dir, "notes.txt"), "no");
    }

    private async Task<(IHost Host, HttpClient Client, ListLogger Log)> StartAsync(string environment = "Development", Action<BevelPagefindOptions>? configure = null,
        Action<BevelOptions>? bevel = null, bool terminal = true)
    {
        var log = new ListLogger();
        var host = await new HostBuilder().ConfigureWebHost(web =>
        {
            web.UseTestServer();
            web.ConfigureServices(s =>
            {
                s.AddSingleton<IHostEnvironment>(new Env(_root, environment));
                s.AddSingleton<ILoggerProvider>(log);
                s.AddBevelPagefind(configure);
                s.Configure<BevelOptions>(o => bevel?.Invoke(o));
            });
            web.Configure(app => { if (terminal) app.Run(c => { c.Response.StatusCode = 418; return Task.CompletedTask; }); });
        }).StartAsync();
        return (host, host.GetTestClient(), log);
    }

    private static string StatusOf(HttpResponseMessage r) => ((int)r.StatusCode).ToString();

    // ---- retention ----

    private (PagefindDevIndex Ret, ListLogger Log) Retention(Action<BevelPagefindOptions>? c = null)
    {
        var o = new BevelPagefindOptions(); c?.Invoke(o);
        var log = new ListLogger();
        return (new PagefindDevIndex(Options.Create(o), new Env(_root, "Development"), new LoggerFactory([log]).CreateLogger<PagefindDevIndex>()), log);
    }

    [Fact]
    public async Task Retention_copies_files_and_writes_sibling_metadata_without_absolute_paths()
    {
        var bundle = Path.Combine(_root, "out", "pagefind"); WriteBundle(bundle);
        var (ret, _) = Retention();
        await ret.RetainAsync(new PagefindIndexBuild(Path.Combine(_root, "out"), bundle, "1.5.2", PagefindTrust.Pinned), default);
        Assert.Equal("js", File.ReadAllText(Path.Combine(Dev, "pagefind.js")));
        Assert.True(File.Exists(Path.Combine(Dev, "fragment", "a.pf_fragment")));
        Assert.False(File.Exists(Path.Combine(Dev, "pagefind-dev.json")));
        var meta = File.ReadAllText(Dev + ".json");
        Assert.Contains("builtAt", meta); Assert.Contains("1.5.2", meta); Assert.Contains("pinned", meta);
        Assert.DoesNotContain(_root, meta);
        Assert.DoesNotContain(Directory.GetFileSystemEntries(Path.GetDirectoryName(Dev)!), p => p.Contains(".tmp-"));
    }

    [Fact]
    public async Task Retention_replaces_previous_index()
    {
        Directory.CreateDirectory(Dev); File.WriteAllText(Path.Combine(Dev, "old.js"), "old");
        var bundle = Path.Combine(_root, "out", "pagefind"); WriteBundle(bundle);
        var (ret, _) = Retention();
        await ret.RetainAsync(new PagefindIndexBuild(_root, bundle, null, PagefindTrust.Pinned), default);
        Assert.False(File.Exists(Path.Combine(Dev, "old.js")));
        Assert.True(File.Exists(Path.Combine(Dev, "pagefind.js")));
    }

    [Fact]
    public async Task Retention_skips_symlinks()
    {
        var bundle = Path.Combine(_root, "out", "pagefind"); WriteBundle(bundle);
        var secret = Path.Combine(_root, "secret.js"); File.WriteAllText(secret, "s");
        try { File.CreateSymbolicLink(Path.Combine(bundle, "link.js"), secret); Directory.CreateSymbolicLink(Path.Combine(bundle, "dirlink"), _root); }
        catch (Exception) { return; } // symlinks unavailable
        var (ret, log) = Retention();
        await ret.RetainAsync(new PagefindIndexBuild(_root, bundle, null, PagefindTrust.Pinned), default);
        Assert.False(File.Exists(Path.Combine(Dev, "link.js")));
        Assert.False(Directory.Exists(Path.Combine(Dev, "dirlink")));
        Assert.True(File.Exists(Path.Combine(Dev, "pagefind.js")));
        Assert.Contains(log.Entries, e => e.Level == LogLevel.Warning && e.Message.Contains("link.js"));
    }

    [Fact]
    public async Task Retention_failed_move_keeps_previous_index_and_cleans_up()
    {
        var bundle = Path.Combine(_root, "out", "pagefind"); WriteBundle(bundle);
        var (ret, log) = Retention();
        var build = new PagefindIndexBuild(Path.Combine(_root, "out"), bundle, null, PagefindTrust.Pinned);
        await ret.RetainAsync(build, default);
        File.WriteAllText(Path.Combine(Dev, "marker.txt"), "old");
        ret.MoveDirectory = (from, to) =>
        {
            if (from.Contains(".tmp-")) throw new IOException("boom");
            Directory.Move(from, to);
        };
        await ret.RetainAsync(build, default);
        Assert.Equal("old", File.ReadAllText(Path.Combine(Dev, "marker.txt")));
        Assert.Contains(log.Entries, e => e.Level == LogLevel.Warning);
        Assert.DoesNotContain(Directory.GetFileSystemEntries(Path.GetDirectoryName(Dev)!), p => p.Contains(".tmp-") || p.Contains(".old-"));
    }

    [Fact]
    public async Task Retention_recovers_interrupted_backup_even_when_new_move_fails()
    {
        var bundle = Path.Combine(_root, "out", "pagefind"); WriteBundle(bundle);
        Directory.CreateDirectory(Dev + ".old-x"); File.WriteAllText(Path.Combine(Dev + ".old-x", "marker.txt"), "prev");
        var (ret, _) = Retention();
        ret.MoveDirectory = (from, to) =>
        {
            if (from.Contains(".tmp-")) throw new IOException("boom");
            Directory.Move(from, to);
        };
        await ret.RetainAsync(new PagefindIndexBuild(_root, bundle, null, PagefindTrust.Pinned), default);
        Assert.Equal("prev", File.ReadAllText(Path.Combine(Dev, "marker.txt")));
        Assert.DoesNotContain(Directory.GetFileSystemEntries(Path.GetDirectoryName(Dev)!), p => p.Contains(".tmp-") || p.Contains(".old-"));
    }

    [Fact]
    public async Task Retention_keeps_interrupted_backup_when_recovery_fails()
    {
        var bundle = Path.Combine(_root, "out", "pagefind"); WriteBundle(bundle);
        var backup = Dev + ".old-x";
        Directory.CreateDirectory(backup); File.WriteAllText(Path.Combine(backup, "marker.txt"), "prev");
        var (ret, log) = Retention();
        ret.MoveDirectory = (_, _) => throw new IOException("boom");
        await ret.RetainAsync(new PagefindIndexBuild(_root, bundle, null, PagefindTrust.Pinned), default);

        // Neither the recovery nor the new index could be moved into place: the backup must survive for a later retry.
        Assert.False(Directory.Exists(Dev));
        Assert.Equal("prev", File.ReadAllText(Path.Combine(backup, "marker.txt")));
        Assert.Contains(log.Entries, e => e.Level == LogLevel.Warning);
        Assert.DoesNotContain(Directory.GetFileSystemEntries(Path.GetDirectoryName(Dev)!), p => p.Contains(".tmp-"));

        // A later retry with working moves recovers it, replaces it with the new index and cleans up.
        ret.MoveDirectory = Directory.Move;
        await ret.RetainAsync(new PagefindIndexBuild(_root, bundle, null, PagefindTrust.Pinned), default);
        Assert.True(File.Exists(Path.Combine(Dev, "pagefind.js")));
        Assert.DoesNotContain(Directory.GetFileSystemEntries(Path.GetDirectoryName(Dev)!), p => p.Contains(".tmp-") || p.Contains(".old-"));
    }

    [Fact]
    public async Task Retention_recovers_interrupted_backup_then_replaces_it_on_success()
    {
        var bundle = Path.Combine(_root, "out", "pagefind"); WriteBundle(bundle);
        Directory.CreateDirectory(Dev + ".old-x"); File.WriteAllText(Path.Combine(Dev + ".old-x", "marker.txt"), "prev");
        var (ret, _) = Retention();
        await ret.RetainAsync(new PagefindIndexBuild(_root, bundle, null, PagefindTrust.Pinned), default);
        Assert.True(File.Exists(Path.Combine(Dev, "pagefind.js")));
        Assert.False(File.Exists(Path.Combine(Dev, "marker.txt")));
        Assert.DoesNotContain(Directory.GetFileSystemEntries(Path.GetDirectoryName(Dev)!), p => p.Contains(".tmp-") || p.Contains(".old-"));
    }

    [Fact]
    public async Task Retention_never_promotes_tmp_leftover()
    {
        var bundle = Path.Combine(_root, "out", "pagefind"); WriteBundle(bundle);
        Directory.CreateDirectory(Dev + ".tmp-x"); File.WriteAllText(Path.Combine(Dev + ".tmp-x", "partial.txt"), "p");
        var (ret, _) = Retention();
        ret.MoveDirectory = (from, to) =>
        {
            if (from.Contains(".tmp-")) throw new IOException("boom");
            Directory.Move(from, to);
        };
        await ret.RetainAsync(new PagefindIndexBuild(_root, bundle, null, PagefindTrust.Pinned), default);
        Assert.False(Directory.Exists(Dev));
        Assert.DoesNotContain(Directory.GetFileSystemEntries(Path.GetDirectoryName(Dev)!), p => p.Contains(".tmp-") || p.Contains(".old-"));
    }

    [Fact]
    public async Task Retention_success_removes_old_backup_and_stale_leftovers()
    {
        var bundle = Path.Combine(_root, "out", "pagefind"); WriteBundle(bundle);
        var (ret, _) = Retention();
        var build = new PagefindIndexBuild(Path.Combine(_root, "out"), bundle, null, PagefindTrust.Pinned);
        await ret.RetainAsync(build, default);
        Directory.CreateDirectory(Dev + ".old-crashed");
        await ret.RetainAsync(build, default);
        Assert.True(File.Exists(Path.Combine(Dev, "pagefind.js")));
        Assert.DoesNotContain(Directory.GetFileSystemEntries(Path.GetDirectoryName(Dev)!), p => p.Contains(".tmp-") || p.Contains(".old-"));
    }

    [Fact]
    public async Task Retention_rejects_escaping_directory_with_warning_not_exception()
    {
        var bundle = Path.Combine(_root, "out", "pagefind"); WriteBundle(bundle);
        var (ret, log) = Retention(o => o.DevIndexDirectory = "../escape");
        await ret.RetainAsync(new PagefindIndexBuild(_root, bundle, null, PagefindTrust.Pinned), default);
        Assert.Contains(log.Entries, e => e.Level == LogLevel.Warning && e.Message.Contains("BEVEL117"));
        Assert.False(Directory.Exists(Path.Combine(Path.GetDirectoryName(_root)!, "escape")));
    }

    [Theory]
    [InlineData("../x")] [InlineData("a/../../x")] [InlineData("/abs")] [InlineData("")]
    public void Validator_rejects_bad_dev_directory(string dir)
    {
        var r = new PagefindOptionsValidator().Validate(null, new BevelPagefindOptions { DevIndexDirectory = dir });
        Assert.True(r.Failed); Assert.Contains("BEVEL117", string.Join(" ", r.Failures!));
    }

    // ---- middleware ----

    [Fact]
    public async Task Serves_with_content_types_under_path_base_and_logs_BEVEL116_once()
    {
        WriteBundle(Dev); File.WriteAllText(Dev + ".json", "{\"builtAt\":\"2026-01-02T03:04:05.0000000Z\"}");
        var (host, client, log) = await StartAsync(bevel: o => o.PathBase = "/bevel");
        using var _ = host;
        foreach (var (path, type) in new[]
        {
            ("pagefind.js", "text/javascript"), ("pagefind-ui.css", "text/css"), ("pagefind-entry.json", "application/json"),
            ("pagefind.en_x.pf_meta", "application/octet-stream"), ("wasm.en.pagefind", "application/octet-stream"),
            ("wasm.unknown.wasm", "application/wasm"), ("fragment/a.pf_fragment", "application/octet-stream"),
        })
        {
            var r = await client.GetAsync("/bevel/pagefind/" + path, TestContext.Current.CancellationToken);
            Assert.Equal(200, (int)r.StatusCode);
            Assert.Equal(type, r.Content.Headers.ContentType!.MediaType);
            Assert.Equal("no-cache", r.Headers.CacheControl!.ToString());
        }

        Assert.Equal("js", await client.GetStringAsync("/bevel/pagefind/pagefind.js", TestContext.Current.CancellationToken));
        var stale = log.Entries.Where(e => e.Message.Contains("BEVEL116")).ToList();
        Assert.Single(stale);
        Assert.Contains("2026-01-02", stale[0].Message);
        Assert.Contains("obj/bevel/pagefind-dev", stale[0].Message);
        Assert.Contains("--bevel-build --bevel-out obj/bevel/site-preview", stale[0].Message);
    }

    [Fact]
    public async Task Runs_before_the_application_pipeline_and_with_UsePathBase_applied_later()
    {
        WriteBundle(Dev);
        var host = await new HostBuilder().ConfigureWebHost(web =>
        {
            web.UseTestServer();
            web.ConfigureServices(s => { s.AddSingleton<IHostEnvironment>(new Env(_root, "Development")); s.AddBevelPagefind(); });
            web.Configure(app => { app.UsePathBase("/bevel"); app.Run(c => { c.Response.StatusCode = 418; return Task.CompletedTask; }); });
        }).StartAsync();
        using var _ = host;
        var c = host.GetTestClient();
        Assert.Equal(200, (int)(await c.GetAsync("/pagefind/pagefind.js", TestContext.Current.CancellationToken)).StatusCode); // no base configured: bare path
        Assert.Equal(418, (int)(await c.GetAsync("/other", TestContext.Current.CancellationToken)).StatusCode);
    }

    private async Task<int> GetWith(string pathBase, string reqPathBase, string path)
    {
        WriteBundle(Dev);
        var log = new ListLogger();
        using var host = await new HostBuilder().ConfigureWebHost(web =>
        {
            web.UseTestServer();
            web.ConfigureServices(s =>
            {
                s.AddSingleton<IHostEnvironment>(new Env(_root, "Development"));
                s.AddSingleton<ILoggerProvider>(log);
                s.AddBevelPagefind();
                s.Configure<BevelOptions>(o => o.PathBase = pathBase);
            });
            web.Configure(app =>
            {
                if (reqPathBase.Length > 0) app.UsePathBase(reqPathBase);
                app.Run(c => { c.Response.StatusCode = 418; return Task.CompletedTask; });
            });
        }).StartAsync();
        return (int)(await host.GetTestClient().GetAsync(path, TestContext.Current.CancellationToken)).StatusCode;
    }

    [Fact]
    public async Task Configured_PathBase_requires_the_base_prefix() =>
        Assert.Equal(418, await GetWith("/bevel", "", "/pagefind/pagefind.js"));

    [Fact]
    public async Task Configured_PathBase_serves_full_path() =>
        Assert.Equal(200, await GetWith("/bevel", "", "/bevel/pagefind/pagefind.js"));

    [Fact]
    public async Task Configured_PathBase_matches_whole_segments() =>
        Assert.Equal(418, await GetWith("/bevel", "", "/bevelx/pagefind/pagefind.js"));

    [Fact]
    public async Task Stripped_form_served_only_with_matching_request_PathBase()
    {
        WriteBundle(Dev);
        var (host, _, _) = await StartAsync(bevel: o => o.PathBase = "/bevel");
        using var _h = host;
        var mw = new PagefindDevIndexMiddleware(c => { c.Response.StatusCode = 418; return Task.CompletedTask; }, host.Services.GetRequiredService<IOptions<BevelPagefindOptions>>(),
            host.Services.GetRequiredService<IOptions<BevelOptions>>(), host.Services.GetRequiredService<IHostEnvironment>(),
            host.Services.GetRequiredService<ILogger<PagefindDevIndexMiddleware>>());
        async Task<int> Run(string reqBase)
        {
            var ctx = new DefaultHttpContext();
            ctx.Request.Method = "GET";
            ctx.Request.PathBase = reqBase;
            ctx.Request.Path = "/pagefind/pagefind.js";
            ctx.Response.Body = new MemoryStream();
            await mw.InvokeAsync(ctx);
            return ctx.Response.StatusCode;
        }
        Assert.Equal(200, await Run("/bevel"));
        Assert.Equal(200, await Run("/BEVEL"));
        Assert.Equal(418, await Run("/other"));
        Assert.Equal(418, await Run(""));
    }

    [Fact]
    public async Task Head_returns_headers_only()
    {
        WriteBundle(Dev);
        var (host, client, _) = await StartAsync();
        using var _h = host;
        var r = await client.SendAsync(new HttpRequestMessage(HttpMethod.Head, "/pagefind/pagefind.js"), TestContext.Current.CancellationToken);
        Assert.Equal(200, (int)r.StatusCode);
        Assert.Equal(2, r.Content.Headers.ContentLength);
        Assert.Empty(await r.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Missing_dir_is_404()
    {
        var (host, client, log) = await StartAsync();
        using var _h = host;
        Assert.Equal(404, (int)(await client.GetAsync("/pagefind/pagefind.js", TestContext.Current.CancellationToken)).StatusCode);
        Assert.DoesNotContain(log.Entries, e => e.Message.Contains("BEVEL116"));
    }

    [Theory]
    [InlineData("/pagefind/%2E%2E%2Fsecret.js")]
    [InlineData("/pagefind/..%5csecret.js")]
    [InlineData("/pagefind/fragment%5c..%5c..%5csecret.js")]
    [InlineData("/pagefind//etc/passwd")]
    [InlineData("/pagefind/fragment/")]
    [InlineData("/pagefind/")]
    [InlineData("/pagefind/notes.txt")]
    [InlineData("/pagefind/missing.js")]
    public async Task Traversal_and_bad_requests_are_404(string url)
    {
        WriteBundle(Dev); File.WriteAllText(Path.Combine(_root, "obj", "bevel", "secret.js"), "s");
        var (host, client, _) = await StartAsync();
        using var _h = host;
        var r = await client.GetAsync(url, TestContext.Current.CancellationToken);
        Assert.Equal(404, (int)r.StatusCode);
    }

    [Theory]
    [InlineData("/pagefind/../secret.js")]
    [InlineData("/pagefind/./pagefind.js")]
    [InlineData("/pagefind/fragment/../pagefind.js")]
    [InlineData("/pagefind/a\\b.js")]
    [InlineData("/pagefind/pagefind.js\0.css")]
    [InlineData("/pagefind/..")]
    public async Task Decoded_dot_segments_backslash_and_nul_are_404_when_they_reach_the_middleware(string path)
    {
        WriteBundle(Dev); File.WriteAllText(Path.Combine(_root, "obj", "bevel", "secret.js"), "s");
        var (host, _, _) = await StartAsync();
        using var _h = host;
        var ctx = new DefaultHttpContext();
        ctx.Request.Method = "GET";
        ctx.Request.Path = path;
        ctx.Response.Body = new MemoryStream();
        var pipeline = host.Services.GetRequiredService<IEnumerable<IStartupFilter>>().First(f => f is PagefindDevIndexStartupFilter);
        var app = new ApplicationBuilder(host.Services);
        pipeline.Configure(a => a.Run(c => { c.Response.StatusCode = 418; return Task.CompletedTask; }))(app);
        await app.Build()(ctx);
        Assert.Equal(404, ctx.Response.StatusCode);
        Assert.Equal(0, ctx.Response.Body.Length);
    }

    [Fact]
    public async Task Symlinked_file_or_directory_is_404()
    {
        WriteBundle(Dev);
        var secret = Path.Combine(_root, "secret.js"); File.WriteAllText(secret, "s");
        try { File.CreateSymbolicLink(Path.Combine(Dev, "link.js"), secret); Directory.CreateSymbolicLink(Path.Combine(Dev, "dl"), _root); }
        catch (Exception) { return; }
        var (host, client, _) = await StartAsync();
        using var _h = host;
        Assert.Equal(404, (int)(await client.GetAsync("/pagefind/link.js", TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(404, (int)(await client.GetAsync("/pagefind/dl/secret.js", TestContext.Current.CancellationToken)).StatusCode);
    }

    [Fact]
    public async Task Post_passes_through_and_is_not_served()
    {
        WriteBundle(Dev);
        var (host, client, _) = await StartAsync();
        using var _h = host;
        var r = await client.PostAsync("/pagefind/pagefind.js", new StringContent("x"), TestContext.Current.CancellationToken);
        Assert.Equal(418, (int)r.StatusCode);
    }

    [Theory]
    [InlineData("Production")] [InlineData("Staging")]
    public async Task Other_environments_are_not_mapped(string env)
    {
        WriteBundle(Dev);
        var (host, client, _) = await StartAsync(env);
        using var _h = host;
        Assert.Equal(418, (int)(await client.GetAsync("/pagefind/pagefind.js", TestContext.Current.CancellationToken)).StatusCode);
    }

    [Fact]
    public async Task Disabled_serving_or_export_mode_is_not_mapped()
    {
        WriteBundle(Dev);
        var (h1, c1, _) = await StartAsync(configure: o => o.ServeDevIndex = false);
        using (h1) Assert.Equal(418, (int)(await c1.GetAsync("/pagefind/pagefind.js", TestContext.Current.CancellationToken)).StatusCode);
        var (h2, c2, _) = await StartAsync(bevel: o => o.ExportOnStart = true);
        using (h2) Assert.Equal(418, (int)(await c2.GetAsync("/pagefind/pagefind.js", TestContext.Current.CancellationToken)).StatusCode);
    }

    [Theory]
    [InlineData("/pagefindX/pagefind.js")]
    [InlineData("/xpagefind/pagefind.js")]
    [InlineData("/pagefind")]
    [InlineData("/other/pagefind/pagefind.js")]
    public async Task Prefix_matches_on_segment_boundaries(string url)
    {
        WriteBundle(Dev);
        var (host, client, _) = await StartAsync();
        using var _h = host;
        Assert.Equal(418, (int)(await client.GetAsync(url, TestContext.Current.CancellationToken)).StatusCode);
    }

    [Fact]
    public async Task Prefix_with_base_requires_the_base()
    {
        WriteBundle(Dev);
        var (host, client, _) = await StartAsync(bevel: o => o.PathBase = "/bevel");
        using var _h = host;
        Assert.Equal(418, (int)(await client.GetAsync("/bevelX/pagefind/pagefind.js", TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(200, (int)(await client.GetAsync("/bevel/pagefind/pagefind.js", TestContext.Current.CancellationToken)).StatusCode);
    }

    [Theory]
    [InlineData("UserSupplied", "user-supplied")]
    [InlineData("Pinned", "pinned")]
    [InlineData("SuppliedHash", "supplied-hash")]
    [InlineData("PublisherChecksum", "publisher-checksum")]
    [InlineData("Unverified", "unverified")]
    public async Task Retention_metadata_records_the_resolvers_trust(string trustName, string wire)
    {
        var bundle = Path.Combine(_root, "out", "pagefind"); WriteBundle(bundle);
        var trust = Enum.Parse<PagefindTrust>(trustName);
        var (ret, _) = Retention();
        await ret.RetainAsync(new PagefindIndexBuild(_root, bundle, "1.6.0", trust), default);
        using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Dev + ".json"));
        Assert.Equal(wire, doc.RootElement.GetProperty("trust").GetString());
        Assert.Equal("1.6.0", doc.RootElement.GetProperty("pagefindVersion").GetString());
    }
}
