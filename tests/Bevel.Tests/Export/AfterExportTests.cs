using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Bevel.Tests;

[Collection(ExitCodeCollection.Name)]
public sealed class AfterExportTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"bevel-afterexport-{Guid.NewGuid():N}");

    public AfterExportTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "wwwroot"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    private string Dist => Path.Combine(_root, "dist");

    private WebApplication Build(Action<BevelOptions>? configure = null, Action<IServiceCollection>? services = null)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = _root });
        builder.Services.AddBevel(o =>
        {
            o.ExportOnStart = false;
            o.OutputPath = Dist;
            o.PathBase = "/bevel";
            o.SiteUrl = "https://example.test";
            configure?.Invoke(o);
        });
        services?.Invoke(builder.Services);
        var app = builder.Build();
        app.MapStatic("/", () => BevelResults.Html("<h1>Home</h1>"));
        app.MapStatic("/about", () => BevelResults.Html("<h1>About</h1>"));
        app.MapStatic("/rss.xml", () => BevelResults.Xml("<rss/>"));
        return app;
    }

    [Fact]
    public async Task OptionsCallback_ReceivesDirectoryPathBaseAndRoutes_AfterFilesAreWritten()
    {
        BevelExportContext? seen = null;
        var indexExisted = false;
        await using var app = Build(o => o.AfterExport.Add((ctx, _) =>
        {
            seen = ctx;
            indexExisted = File.Exists(Path.Combine(ctx.OutputDirectory, "index.html"));
            return Task.CompletedTask;
        }));

        await app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(seen);
        Assert.True(indexExisted);
        Assert.Equal(Path.GetFullPath(Dist), seen!.OutputDirectory);
        Assert.Equal("/bevel", seen.PathBase);
        Assert.Equal("https://example.test", seen.SiteUrl);
        Assert.Equal(["/", "/about", "/rss.xml"], seen.Routes.Order(StringComparer.Ordinal).Order().ToArray());
        Assert.Equal(3, seen.Result.Files.Count);
    }

    private sealed class RecordingStep(List<string> log) : IBevelExportStep
    {
        public async Task RunAsync(BevelExportContext context, CancellationToken cancellationToken)
        {
            await Task.Yield();
            log.Add("step:" + context.Routes.Count);
        }
    }

    [Fact]
    public async Task DiSteps_RunAfterOptionsCallbacks_InRegistrationOrder_WithDependencies()
    {
        var log = new List<string>();
        await using var app = Build(
            o => o.AfterExport.Add((_, _) =>
            {
                log.Add("callback");
                return Task.CompletedTask;
            }),
            s =>
            {
                s.AddSingleton(log);
                s.AddBevelExportStep<RecordingStep>();
                s.AddBevelExportStep((_, _) =>
                {
                    log.Add("inline");
                    return Task.CompletedTask;
                });
            });

        await app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(["callback", "step:3", "inline"], log);
    }

    [Fact]
    public async Task FailingStep_FailsTheExport_NamesTheStep_AndSkipsLaterSteps()
    {
        var laterRan = false;
        await using var app = Build(o =>
        {
            o.AfterExport.Add((_, _) => throw new InvalidOperationException("index build failed"));
            o.AfterExport.Add((_, _) =>
            {
                laterRan = true;
                return Task.CompletedTask;
            });
        });

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken));

        Assert.Contains("AfterExport[0]", ex.Message);
        Assert.Contains("index build failed", ex.Message);
        Assert.False(laterRan);
    }

    [Fact]
    public async Task Cancellation_PropagatesUnwrapped()
    {
        using var cts = new CancellationTokenSource();
        await using var app = Build(o => o.AfterExport.Add(async (_, ct) =>
        {
            await cts.CancelAsync();
            ct.ThrowIfCancellationRequested();
        }));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            app.ExportStaticSiteAsync(cancellationToken: cts.Token));
    }

    [Fact]
    public async Task StepsDoNotRun_WhenTheExportItselfFails()
    {
        var ran = false;
        await using var app = Build(o => o.AfterExport.Add((_, _) =>
        {
            ran = true;
            return Task.CompletedTask;
        }));
        app.MapStatic("/about/", () => BevelResults.Html("dup"));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.False(ran);
    }

    [Fact]
    public async Task ExportMode_FailingStep_SetsExitCode1()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = _root });
        builder.AddBevel(o =>
        {
            o.ExportOnStart = true;
            o.ExportOutputPath = Dist;
            o.AfterExport.Add((_, _) => throw new InvalidOperationException("link check failed"));
        });
        await using var app = builder.Build();
        app.MapStatic("/", () => BevelResults.Html("ok"));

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
}
