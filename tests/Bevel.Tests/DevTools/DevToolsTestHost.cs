using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Bevel.Tests.DevTools;

/// <summary>A panel defined by a delegate, for tests.</summary>
internal sealed class LambdaPanel(
    string id,
    DevToolsPanelScope scope = DevToolsPanelScope.Both,
    int order = 0,
    Func<DevToolsContext, CancellationToken, ValueTask<DevToolsPanelResult>>? get = null) : IBevelDevToolsPanel
{
    public string Id => id;
    public string Title => "Title " + id;
    public int Order => order;
    public DevToolsPanelScope Scope => scope;

    public ValueTask<DevToolsPanelResult> GetAsync(DevToolsContext context, CancellationToken cancellationToken)
    {
        return get is null
            ? ValueTask.FromResult(DevToolsPanelResult.Ok("ok " + id, new DevToolsTextBlock("hello " + id)))
            : get(context, cancellationToken);
    }
}

internal sealed record DevToolsResponse(int Status, IHeaderDictionary Headers, string Body)
{
    public JsonElement Json => JsonDocument.Parse(Body).RootElement;
}

/// <summary>A TestServer app with Bevel, the dev tools and a few routes.</summary>
internal sealed class DevToolsTestHost : IAsyncDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"bevel-devtools-{Guid.NewGuid():N}");
    private WebApplication _app = null!;

    public CollectingLoggerProvider Logs { get; } = new();
    public IServiceProvider Services => _app.Services;
    public string Root => _root;

    public static async Task<DevToolsTestHost> StartAsync(
        Action<BevelOptions>? configure = null,
        string environment = "Development",
        IEnumerable<IBevelDevToolsPanel>? panels = null,
        Action<WebApplication>? pipeline = null,
        bool corePanels = false,
        Action<IServiceCollection>? configureServices = null)
    {
        var host = new DevToolsTestHost();
        Directory.CreateDirectory(Path.Combine(host._root, "wwwroot"));
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ContentRootPath = host._root, WebRootPath = Path.Combine(host._root, "wwwroot"),
            EnvironmentName = environment
        });
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();
        builder.Logging.AddProvider(host.Logs);
        builder.Services.AddSingleton<TestArticleStore>();
        builder.Services.AddBevel(o =>
        {
            o.ExportOnStart = false;
            o.IsDevelopment = true;
            configure?.Invoke(o);
        });
        configureServices?.Invoke(builder.Services);
        if (!corePanels)
            foreach (var d in builder.Services.Where(static d => d.ServiceType == typeof(IBevelDevToolsPanel) &&
                                                                d.ImplementationType?.Assembly == typeof(BevelOptions).Assembly).ToList())
                builder.Services.Remove(d);
        foreach (var p in panels ?? [new LambdaPanel("test.panel")])
            builder.Services.AddSingleton(typeof(IBevelDevToolsPanel), p);
        var app = builder.Build();
        pipeline?.Invoke(app);
        app.MapStatic<Components.TestHomePage>("/");
        app.MapStatic<Components.TestPostPage>("/posts/{Slug}", (TestArticleStore s) => s.Articles);
        app.MapStaticPaged<Components.TestPagedPage>("/archive/page/{PageNumber}", (TestArticleStore s) => s.Articles, 2);
        app.MapGet("/api/ping", () => Results.Ok(new { ok = true }));
        host._app = app;
        await app.StartAsync(TestContext.Current.CancellationToken);
        return host;
    }

    public async Task<DevToolsResponse> SendAsync(
        string pathAndQuery,
        string method = "GET",
        string? ip = "127.0.0.1",
        string? host = "localhost",
        bool devToolsHeader = true,
        Action<HttpContext>? tweak = null)
    {
        var q = pathAndQuery.IndexOf('?');
        var ctx = await _app.GetTestServer().SendAsync(c =>
        {
            c.Request.Method = method;
            c.Request.Path = q >= 0 ? pathAndQuery[..q] : pathAndQuery;
            if (q >= 0) c.Request.QueryString = new QueryString(pathAndQuery[q..]);
            c.Request.Host = host is null ? default : new HostString(host);
            c.Connection.RemoteIpAddress = ip is null ? null : IPAddress.Parse(ip);
            if (devToolsHeader) c.Request.Headers["X-Bevel-DevTools"] = "1";
            tweak?.Invoke(c);
        }, TestContext.Current.CancellationToken);
        using var reader = new StreamReader(ctx.Response.Body);
        return new DevToolsResponse(ctx.Response.StatusCode, ctx.Response.Headers, await reader.ReadToEndAsync());
    }

    public async Task<byte[]> SendRawAsync(string path)
    {
        var ctx = await _app.GetTestServer().SendAsync(c =>
        {
            c.Request.Method = "GET";
            c.Request.Path = path;
            c.Request.Host = new HostString("localhost");
            c.Connection.RemoteIpAddress = IPAddress.Loopback;
        }, TestContext.Current.CancellationToken);
        using var ms = new MemoryStream();
        await ctx.Response.Body.CopyToAsync(ms, TestContext.Current.CancellationToken);
        return ms.ToArray();
    }

    public async ValueTask DisposeAsync()
    {
        await _app.DisposeAsync();
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }
}
