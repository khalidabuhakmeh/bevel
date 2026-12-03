using System.Net;
using System.Net.Sockets;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Bevel.Tests.Components;
using Xunit;

namespace Bevel.Tests;

[Collection(ExitCodeCollection.Name)]
public sealed class ExportOnStartTests : IDisposable
{
    private readonly string _root;

    public ExportOnStartTests()
    {
        _root = Path.Combine(Path.GetTempPath(), $"bevel-export-start-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(_root, "wwwroot"));
        File.WriteAllText(Path.Combine(_root, "wwwroot", "site.css"), "x{}");
    }

    public static TheoryData<string[], bool, string?> ArgCases => new()
    {
        { new[] { "--bevel-build" }, true, null },
        { new[] { "--bevel-build", "--other" }, true, null },
        { new[] { "--bevel-build", "dist2" }, true, "dist2" },
        { new[] { "--bevel-build=foo" }, true, "foo" },
        { new[] { "--bevel-build", "--bevel-out", "o" }, true, "o" },
        { new[] { "--bevel-build", "--bevel-out=o2" }, true, "o2" },
        { new[] { "--BEVEL-BUILD", "--other" }, true, null },
        { new[] { "--bevel-out", "o" }, false, "o" },
        { Array.Empty<string>(), false, null }
    };

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    private WebApplication Build(Action<BevelOptions> configure, params string[] urls)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = _root });
        if (urls.Length > 0) builder.WebHost.UseUrls(urls);
        builder.Services.AddBevel(configure);
        return builder.Build();
    }

    [Fact]
    public async Task ExportMode_RunAsyncReturnsAndWritesFiles_WithoutBindingPorts()
    {
        var port = FreePort();
        var dist = Path.Combine(_root, "out");
        await using var app = Build(o =>
            {
                o.ExportOnStart = true;
                o.ExportOutputPath = dist;
            }, $"http://127.0.0.1:{port}");
        app.MapStatic<TestHomePage>("/");

        Assert.IsType<BevelNoopServer>(app.Services.GetRequiredService<IServer>());

        // Port must be free (and stay free while exporting): bind it ourselves.
        using var listener = new TcpListener(IPAddress.Loopback, port);
        listener.Start();

        await app.RunAsync().WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        Assert.True(File.Exists(Path.Combine(dist, "index.html")));
        Assert.True(File.Exists(Path.Combine(dist, "site.css")));
    }

    [Fact]
    public async Task ExportMode_SuppressesConsoleLifetimeStatusMessages()
    {
        await using var on = Build(o => o.ExportOnStart = true);
        Assert.True(on.Services.GetRequiredService<IOptions<ConsoleLifetimeOptions>>().Value.SuppressStatusMessages);
        await using var off = Build(o => o.ExportOnStart = false);
        Assert.False(off.Services.GetRequiredService<IOptions<ConsoleLifetimeOptions>>().Value.SuppressStatusMessages);
    }

    [Fact]
    public async Task NormalMode_DoesNotReplaceServer()
    {
        await using var app = Build(o => o.ExportOnStart = false);
        Assert.IsNotType<BevelNoopServer>(app.Services.GetRequiredService<IServer>());
    }

    [Fact]
    public async Task ExportMode_Failure_ReturnsCleanlyWithExitCode1()
    {
        var dist = Path.Combine(_root, "bad");
        await using var app = Build(o =>
        {
            o.ExportOnStart = true;
            o.ExportOutputPath = dist;
        });
        app.MapStatic<TestHomePage>("/about");
        app.MapStatic<TestHomePage>("/about/");

        var previous = Environment.ExitCode;
        try
        {
            await app.RunAsync().WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
            Assert.Equal(1, Environment.ExitCode);
        }
        finally
        {
            Environment.ExitCode = previous;
        }
    }

    [Fact]
    public async Task ConfigureCallback_RunsExactlyOnce()
    {
        var calls = 0;
        await using var app = Build(o =>
        {
            calls++;
            o.ExportOnStart = true;
            o.ExportOutputPath = Path.Combine(_root, "o1");
        });
        app.MapStatic<TestHomePage>("/");
        await app.RunAsync().WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task ExportOnStart_SetViaConfigureAfterAddBevel_IsHonoured()
    {
        var dist = Path.Combine(_root, "late");
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = _root });
        builder.Services.AddBevel();
        builder.Services.Configure<BevelOptions>(o =>
        {
            o.ExportOnStart = true;
            o.ExportOutputPath = dist;
        });
        await using var app = builder.Build();
        app.MapStatic<TestHomePage>("/");
        Assert.IsType<BevelNoopServer>(app.Services.GetRequiredService<IServer>());
        await app.RunAsync().WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        Assert.True(File.Exists(Path.Combine(dist, "index.html")));
    }

    [Fact]
    public async Task BuilderOverload_ServerRegisteredAfterAddBevel_StillNoop_NoPortBound()
    {
        var port = FreePort();
        var dist = Path.Combine(_root, "late-kestrel");
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = _root });
        builder.AddBevel(o =>
        {
            o.ExportOnStart = true;
            o.ExportOutputPath = dist;
        });
        builder.WebHost.UseKestrel();
        builder.WebHost.UseUrls($"http://127.0.0.1:{port}");
        builder.Services.AddSingleton<IServer, BevelNoopServer>(); // someone else's late registration
        builder.Services.AddSingleton<IServer, KestrelServer>(sp =>
            throw new InvalidOperationException("real server must not be constructed"));
        await using var app = builder.Build();
        app.MapStatic<TestHomePage>("/");
        Assert.IsType<BevelNoopServer>(app.Services.GetRequiredService<IServer>());

        using var listener = new TcpListener(IPAddress.Loopback, port);
        listener.Start();
        await app.RunAsync().WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        Assert.True(File.Exists(Path.Combine(dist, "index.html")));
    }

    [Fact]
    public async Task ServicesOverload_ServerRegisteredAfter_FailsFastBeforeStart()
    {
        var port = FreePort();
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = _root });
        builder.Services.AddBevel(o =>
        {
            o.ExportOnStart = true;
            o.ExportOutputPath = Path.Combine(_root, "x");
        });
        builder.Services.AddSingleton<IServer, OtherServer>();
        builder.WebHost.UseUrls($"http://127.0.0.1:{port}");
        await using var app = builder.Build();
        app.MapStatic<TestHomePage>("/");

        var previous = Environment.ExitCode;
        try
        {
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                app.RunAsync().WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken));
            Assert.Contains("builder.AddBevel()", ex.Message);
            Assert.False(OtherServer.Started);
            Assert.False(Directory.Exists(Path.Combine(_root, "x")));
        }
        finally
        {
            Environment.ExitCode = previous;
        }
    }

    [Fact]
    public async Task TestServer_AfterBuilderAddBevel_ExportsWithoutServing()
    {
        var dist = Path.Combine(_root, "ts");
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = _root });
        builder.AddBevel(o =>
        {
            o.ExportOnStart = true;
            o.ExportOutputPath = dist;
        });
        builder.WebHost.UseTestServer();
        await using var app = builder.Build();
        app.MapStatic<TestHomePage>("/");
        Assert.IsType<BevelNoopServer>(app.Services.GetRequiredService<IServer>());
        await app.RunAsync().WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        Assert.True(File.Exists(Path.Combine(dist, "index.html")));
    }

    [Theory]
    [MemberData(nameof(ArgCases))]
    public void ParseArgs(string[] args, bool enabled, string? dir)
    {
        Assert.Equal(enabled, BevelExportMode.TryParse(args, _ => null, out var d));
        Assert.Equal(dir, d);
    }

    [Theory]
    [InlineData("true")]
    [InlineData("1")]
    public void ParseEnv(string value)
    {
        string? Env(string k)
        {
            return k switch { "BEVEL_BUILD" => value, "BEVEL_OUT" => "envout", _ => null };
        }

        Assert.True(BevelExportMode.TryParse([], Env, out var d));
        Assert.Equal("envout", d);
        Assert.True(BevelExportMode.TryParse(["--bevel-build", "x"], Env, out d));
        Assert.Equal("x", d);
        Assert.False(BevelExportMode.TryParse([], k => k == "BEVEL_BUILD" ? "no" : null, out _));
    }

    private static int FreePort()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        var p = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return p;
    }

    private sealed class OtherServer : IServer
    {
        public static bool Started;

        public IFeatureCollection Features { get; } =
            new FeatureCollection();

        public Task StartAsync<TContext>(IHttpApplication<TContext> application, CancellationToken cancellationToken)
            where TContext : notnull
        {
            Started = true;
            return Task.CompletedTask;
        }

        public Task StopAsync(CancellationToken cancellationToken)
        {
            return Task.CompletedTask;
        }

        public void Dispose()
        {
        }
    }
}
