using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Bevel.Minify;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Bevel.Minify.Tests.TestSite;

internal sealed class LogEntry(LogLevel level, string category, string message)
{
    public LogLevel Level { get; } = level;
    public string Category { get; } = category;
    public string Message { get; } = message;
}

internal sealed class CollectingLoggerProvider : ILoggerProvider
{
    private readonly List<LogEntry> _entries = [];

    public IReadOnlyList<LogEntry> Entries
    {
        get
        {
            lock (_entries) return _entries.ToList();
        }
    }

    public ILogger CreateLogger(string categoryName) => new Logger(this, categoryName);

    public void Dispose()
    {
    }

    private sealed class Logger(CollectingLoggerProvider owner, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            lock (owner._entries) owner._entries.Add(new LogEntry(logLevel, category, formatter(state, exception)));
        }
    }
}

/// <summary>Temp content root plus helpers to build TestServer-backed Bevel hosts. Everything is cleaned up on dispose.</summary>
public abstract class SiteTestBase : IDisposable
{
    private readonly List<WebApplication> _apps = [];

    protected string Root { get; } = Path.Combine(Path.GetTempPath(), $"bevel-minify-{Guid.NewGuid():N}");

    internal CollectingLoggerProvider Logs { get; } = new();

    protected CancellationToken Ct => TestContext.Current.CancellationToken;

    protected SiteTestBase()
    {
        Directory.CreateDirectory(Path.Combine(Root, "wwwroot"));
    }

    public void Dispose()
    {
        foreach (var app in _apps)
            app.DisposeAsync().AsTask().GetAwaiter().GetResult();
        try
        {
            if (Directory.Exists(Root)) Directory.Delete(Root, true);
        }
        catch (IOException)
        {
        }
    }

    protected string Path_(string rel) => Path.Combine(Root, rel.Replace('/', Path.DirectorySeparatorChar));

    protected string Write(string rel, string content)
    {
        var full = Path_(rel);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, content, new UTF8Encoding(false));
        return full;
    }

    protected string Dist(string rel) => Path_("dist/" + rel);

    protected WebApplication Build(
        Action<WebApplication>? map = null,
        string environment = "Production",
        Action<BevelMinifyOptions>? minify = null,
        Action<BevelOptions>? bevel = null,
        bool addMinify = true,
        Action<IServiceCollection>? services = null,
        bool distOutput = true)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ContentRootPath = Root, WebRootPath = Path.Combine(Root, "wwwroot"), EnvironmentName = environment
        });
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();
        builder.Logging.AddProvider(Logs);
        if (addMinify) builder.Services.AddBevelMinify(minify);
        builder.Services.AddBevel(o =>
        {
            o.ExportOnStart = false;
            if (distOutput) o.OutputPath = Path.Combine(Root, "dist");
            bevel?.Invoke(o);
        });
        services?.Invoke(builder.Services);
        var app = builder.Build();
        map?.Invoke(app);
        _apps.Add(app);
        return app;
    }

    protected async Task<WebApplication> Start(WebApplication app)
    {
        await app.StartAsync(Ct);
        return app;
    }

    protected async Task<(HttpResponseMessage Response, string Body)> Get(WebApplication app, string url,
        Action<HttpRequestMessage>? tweak = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        tweak?.Invoke(request);
        var res = await app.GetTestClient().SendAsync(request, Ct);
        return (res, await res.Content.ReadAsStringAsync(Ct));
    }

    /// <summary>GET through the TestServer with a loopback peer so the DevTools toolbar can inject.</summary>
    protected async Task<string> GetWithPeer(WebApplication app, string path)
    {
        var ctx = await app.GetTestServer().SendAsync(c =>
        {
            c.Request.Method = "GET";
            c.Request.Path = path;
            c.Request.Host = new HostString("localhost");
            c.Connection.RemoteIpAddress = IPAddress.Loopback;
        }, Ct);
        using var reader = new StreamReader(ctx.Response.Body);
        return await reader.ReadToEndAsync(Ct);
    }

    protected static string Sha(string path) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));

    protected static string Sha(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    internal static class Samples
    {
        public const string Css = "/* a comment */\nbody {\n    margin : 0px ;\n    color : #ff0000 ;\n}\n\n.a   .b { padding : 0 }\n";
        public const string Js = "// comment\nfunction   add ( first , second )  {\n    var   total = first + second ;\n    return total ;\n}\nconsole.log( add( 1 , 2 ) ) ;\n";
        public const string Html = "<!DOCTYPE html>\n<html>\n<head>\n    <title>T</title>\n</head>\n<body>\n    <!-- gone -->\n    <p>\n        Hello      world\n    </p>\n</body>\n</html>\n";
    }
}
