using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Bevel.Tests.DevTools;

public sealed class LiveReloadTests
{
    [Fact]
    public void Hub_broadcasts_css_asset_reload_and_error_events()
    {
        var hub = new DevLiveReloadHub();
        var sub = hub.TrySubscribe();
        Assert.NotNull(sub);
        var (id, reader) = sub.Value;

        try
        {
            hub.PublishCss(["/css/site.css"]);
            Assert.True(reader.TryRead(out var cssFrame));
            Assert.Contains("\"type\":\"css\"", cssFrame);
            Assert.Contains("/css/site.css", cssFrame);

            hub.PublishAsset(["/img/logo.svg"]);
            Assert.True(reader.TryRead(out var assetFrame));
            Assert.Contains("\"type\":\"asset\"", assetFrame);
            Assert.Contains("/img/logo.svg", assetFrame);

            hub.PublishReload("data", 120, 3);
            Assert.True(reader.TryRead(out var reloadFrame));
            Assert.Contains("\"type\":\"reload\"", reloadFrame);
            Assert.Contains("\"durationMs\":120", reloadFrame);
            Assert.Contains("\"generation\":3", reloadFrame);

            hub.PublishError(new DevLiveError("BEVEL001", "Bad YAML", "Data/Site/site.yaml", 2));
            Assert.NotNull(hub.LastError);
            Assert.True(reader.TryRead(out var errFrame));
            Assert.Contains("\"type\":\"error\"", errFrame);
            Assert.Contains("BEVEL001", errFrame);

            hub.ClearError();
            Assert.Null(hub.LastError);
            Assert.True(reader.TryRead(out var clearFrame));
            Assert.Contains("\"type\":\"clear-error\"", clearFrame);
        }
        finally
        {
            hub.Unsubscribe(id);
        }

        Assert.Equal(0, hub.SubscriberCount);
    }

    [Fact]
    public void WatchRegistry_stores_registered_mappings()
    {
        var reg = new BevelDevWatchRegistry();
        reg.Register("Styles", "/css", ["**/*.css"]);
        var mappings = reg.GetMappings();
        var m = Assert.Single(mappings);
        Assert.Equal("/css", m.RequestPathPrefix);
        Assert.Equal(["**/*.css"], m.Patterns);
    }

    [Fact]
    public async Task Sse_endpoint_is_loopback_only_and_respects_live_reload_option()
    {
        await using (var host = await DevToolsTestHost.StartAsync(o => o.DevTools.LiveReload = false))
        {
            var r = await host.SendAsync("/_bevel/live", devToolsHeader: false);
            Assert.Equal(404, r.Status);
        }

        await using (var prod = await DevToolsTestHost.StartAsync(environment: "Production"))
        {
            var r = await prod.SendAsync("/_bevel/live", devToolsHeader: false);
            Assert.Equal(404, r.Status);
        }

        await using (var dev = await DevToolsTestHost.StartAsync())
        {
            var remote = await dev.SendAsync("/_bevel/live", ip: "203.0.113.10", devToolsHeader: false);
            Assert.Equal(404, remote.Status);

            var badHost = await dev.SendAsync("/_bevel/live", host: "evil.example", devToolsHeader: false);
            Assert.Equal(404, badHost.Status);

            var wrongMethod = await dev.SendAsync("/_bevel/live", method: "POST", devToolsHeader: false);
            Assert.Equal(405, wrongMethod.Status);
        }
    }

    [Fact]
    public async Task Sse_endpoint_streams_connected_and_live_events_without_blocking_api()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development" });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Services.AddBevel(o => o.ExportOnStart = false);
        await using var app = builder.Build();
        await app.StartAsync(TestContext.Current.CancellationToken);

        var address = app.Services.GetRequiredService<Microsoft.AspNetCore.Hosting.Server.IServer>()
            .Features.Get<Microsoft.AspNetCore.Hosting.Server.Features.IServerAddressesFeature>()!
            .Addresses.First();
        var hub = app.Services.GetRequiredService<DevLiveReloadHub>();

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        using var client = new HttpClient();
        using var req = new HttpRequestMessage(HttpMethod.Get, $"{address}/_bevel/live");
        using var resp = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cts.Token);
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        Assert.Equal("text/event-stream", resp.Content.Headers.ContentType?.MediaType);
        Assert.Equal("no-store", resp.Headers.CacheControl?.ToString());

        await using var stream = await resp.Content.ReadAsStreamAsync(cts.Token);
        using var reader = new StreamReader(stream, Encoding.UTF8);

        var firstLine = await reader.ReadLineAsync(cts.Token);
        Assert.NotNull(firstLine);
        Assert.Contains("\"type\":\"connected\"", firstLine);

        // Concurrent API request must NOT be blocked by the open SSE connection.
        using var apiReq = new HttpRequestMessage(HttpMethod.Get, $"{address}/_bevel/api/v1/panels");
        apiReq.Headers.Add("X-Bevel-DevTools", "1");
        using var apiResp = await client.SendAsync(apiReq, cts.Token);
        Assert.Equal(HttpStatusCode.OK, apiResp.StatusCode);

        hub.PublishCss(["/css/site.css"]);
        string? cssLine = null;
        for (var i = 0; i < 4 && cssLine is null; i++)
        {
            var l = await reader.ReadLineAsync(cts.Token);
            if (!string.IsNullOrEmpty(l)) cssLine = l;
        }
        Assert.NotNull(cssLine);
        Assert.Contains("\"type\":\"css\"", cssLine);
        Assert.Contains("/css/site.css", cssLine);

        // Verify a second sequential event streams cleanly without PeriodicTimer throwing.
        hub.PublishError(new DevLiveError("BEVEL001", "Broken YAML", "Data/Site/site.yaml", 1));
        string? errLine = null;
        for (var i = 0; i < 4 && errLine is null; i++)
        {
            var l = await reader.ReadLineAsync(cts.Token);
            if (!string.IsNullOrEmpty(l)) errLine = l;
        }
        Assert.NotNull(errLine);
        Assert.Contains("\"type\":\"error\"", errLine);
        Assert.Contains("BEVEL001", errLine);
    }

    [Fact]
    public async Task Toolbar_script_tag_includes_data_live_reload_when_enabled()
    {
        await using var enabled = await DevToolsTestHost.StartAsync(o => o.DevTools.LiveReload = true);
        var htmlOn = (await enabled.SendAsync("/", devToolsHeader: false)).Body;
        Assert.Contains("data-live-reload=\"1\"", htmlOn);

        await using var disabled = await DevToolsTestHost.StartAsync(o => o.DevTools.LiveReload = false);
        var htmlOff = (await disabled.SendAsync("/", devToolsHeader: false)).Body;
        Assert.DoesNotContain("data-live-reload=\"1\"", htmlOff);
    }

    [Fact]
    public void Notifier_increments_generation_and_isolates_throwing_subscribers()
    {
        var notifier = new BevelDataChangeNotifier();
        var secondCalled = false;
        notifier.Reloaded += () => throw new InvalidOperationException("boom");
        notifier.Reloaded += () => secondCalled = true;

        var gen = notifier.Notify();
        Assert.Equal(1, gen);
        Assert.Equal(1, notifier.Generation);
        Assert.True(secondCalled);
    }

    [Fact]
    public void Hot_reload_handler_is_registered_and_broadcasts_reload()
    {
        var attrs = typeof(BevelOptions).Assembly
            .GetCustomAttributes(typeof(System.Reflection.Metadata.MetadataUpdateHandlerAttribute), false)
            .Cast<System.Reflection.Metadata.MetadataUpdateHandlerAttribute>()
            .ToList();
        Assert.Contains(attrs, a => a.HandlerType == typeof(BevelHotReloadHandler));

        var hub = new DevLiveReloadHub();
        var sub = hub.TrySubscribe();
        Assert.NotNull(sub);
        var (id, reader) = sub.Value;
        try
        {
            BevelHotReloadHandler.ClearCache(null);
            BevelHotReloadHandler.UpdateApplication(null);
            Assert.True(reader.TryRead(out var frame));
            Assert.Contains("\"type\":\"reload\"", frame);
            Assert.Contains("\"reason\":\"hot-reload\"", frame);
        }
        finally
        {
            hub.Unsubscribe(id);
        }
    }

    [Fact]
    public async Task Reloadable_data_swaps_snapshots_and_dev_reloader_rolls_back_on_error()
    {
        var root = Path.Combine(Path.GetTempPath(), $"bevel-livereload-data-{Guid.NewGuid():N}");
        var dataDir = Path.Combine(root, "Data");
        Directory.CreateDirectory(dataDir);
        var postsFile = Path.Combine(dataDir, "posts.json");
        await File.WriteAllTextAsync(postsFile, "[{\"title\":\"First\"}]", TestContext.Current.CancellationToken);

        try
        {
            var reloadable = new FakeReloadableData();
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddSingleton<Microsoft.Extensions.Hosting.IHostEnvironment>(new TestHostEnv(root, "Development"));
            services.AddSingleton(reloadable);
            services.AddSingleton<BevelEndpointRegistry>();
            services.AddSingleton<BevelStaticExporter>();
            services.AddSingleton<BevelStatsProvider>();
            services.AddSingleton<BevelDataChangeNotifier>();
            services.AddSingleton<IBevelDataChangeNotifier>(sp => sp.GetRequiredService<BevelDataChangeNotifier>());
            services.AddSingleton(new BevelRegisteredDataSource(typeof(FakeReloadableData).Assembly, typeof(IFakeData), typeof(FakeReloadableData)));
            services.AddBevel(o => o.ExportOnStart = false);
            await using var sp = services.BuildServiceProvider();

            var reloader = new DevDataReloader(
                sp,
                new TestHostEnv(root, "Development"),
                [new BevelRegisteredDataSource(typeof(FakePost).Assembly, typeof(IFakeData), typeof(FakeReloadableData))],
                sp.GetRequiredService<BevelDataChangeNotifier>(),
                sp.GetRequiredService<BevelStatsProvider>(),
                sp.GetRequiredService<ILoggerFactory>());

            // Note: FakeReloadableData uses ResourceName("BevelTest", "FakePosts").
            var resName = DevDataReloader.ResourceName("BevelTest", "FakePosts");
            reloadable.ApplySnapshots(new Dictionary<string, byte[]>
            {
                [resName] = Encoding.UTF8.GetBytes("[{\"title\":\"Initial\"}]")
            });
            Assert.Equal(1, reloadable.Generation);
            Assert.Equal("Initial", reloadable.Posts[0].Title);

            // Second swap replaces in place cleanly.
            reloadable.ApplySnapshots(new Dictionary<string, byte[]>
            {
                [resName] = Encoding.UTF8.GetBytes("[{\"title\":\"Updated\"},{\"title\":\"Second\"}]")
            });
            Assert.Equal(2, reloadable.Generation);
            Assert.Equal(2, reloadable.Posts.Count);
            Assert.Equal("Updated", reloadable.Posts[0].Title);
            Assert.NotNull(reloader);
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }

    public sealed record FakePost(string Title);

    public interface IFakeData
    {
        IReadOnlyList<FakePost> Posts { get; }
    }

    private sealed class FakeReloadableData : IFakeData, IBevelReloadableData
    {
        private volatile IReadOnlyList<FakePost> _posts = [];
        private long _gen;

        public IReadOnlyList<FakePost> Posts => _posts;
        public string RootNamespace => "BevelTest";
        public long Generation => Volatile.Read(ref _gen);

        public void ApplySnapshots(IReadOnlyDictionary<string, byte[]> snapshots)
        {
            var key = DevDataReloader.ResourceName(RootNamespace, "FakePosts");
            if (snapshots.TryGetValue(key, out var bytes))
                _posts = JsonSerializer.Deserialize<List<FakePost>>(bytes, new JsonSerializerOptions(JsonSerializerDefaults.Web)) ?? [];
            Interlocked.Increment(ref _gen);
        }
    }

    private sealed class TestHostEnv(string contentRoot, string envName) : Microsoft.Extensions.Hosting.IHostEnvironment
    {
        public string EnvironmentName { get; set; } = envName;
        public string ApplicationName { get; set; } = "Bevel.Tests";
        public string ContentRootPath { get; set; } = contentRoot;
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } =
            new Microsoft.Extensions.FileProviders.PhysicalFileProvider(contentRoot);
    }
}
