using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Bevel.Tests.Components;
using Xunit;

namespace Bevel.Tests;

/// <summary>A commit interrupted midway is recoverable through the pending journal.</summary>
public sealed class ExportRecoveryTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"bevel-recovery-{Guid.NewGuid():N}");
    private string _version = "v1";

    private string Out => Path.Combine(_root, "out");
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    private WebApplication Build()
    {
        Directory.CreateDirectory(Path.Combine(_root, "wwwroot"));
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            { ContentRootPath = _root, WebRootPath = Path.Combine(_root, "wwwroot") });
        builder.Services.AddSingleton<TestArticleStore>();
        builder.Services.AddBevel(o =>
        {
            o.ExportOnStart = false;
            o.OutputPath = Out;
        });
        var app = builder.Build();
        app.MapStatic("/a.txt", () => BevelResults.Text("a-" + _version));
        app.MapStatic("/b.txt", () => BevelResults.Text("b-" + _version));
        app.MapStatic("/c.txt", () => BevelResults.Text("c-" + _version));
        return app;
    }

    private string Read(string name) => File.ReadAllText(Path.Combine(Out, name));

    [Fact]
    public async Task InterruptedCommit_IsRepairedByTheNextExport()
    {
        await using var app = Build();
        var exporter = app.Services.GetRequiredService<BevelStaticExporter>();
        await exporter.ExportAsync(Out, Ct);
        Assert.Equal("a-v1", Read("a.txt"));
        Assert.False(File.Exists(Path.Combine(Out, BevelOutputManifest.PendingFileName)));

        _version = "v2";
        exporter.FailurePoint = (step, i) =>
        {
            if (step == "file-committed" && i == 0) throw new InvalidOperationException("killed");
        };
        await Assert.ThrowsAsync<InvalidOperationException>(() => exporter.ExportAsync(Out, Ct));
        // One file replaced, the manifest still old, the journal present.
        Assert.Equal("a-v2", Read("a.txt"));
        Assert.Equal("b-v1", Read("b.txt"));
        Assert.True(File.Exists(Path.Combine(Out, BevelOutputManifest.PendingFileName)));

        exporter.FailurePoint = null;
        await exporter.ExportAsync(Out, Ct); // no "modified since" refusal
        Assert.Equal("a-v2", Read("a.txt"));
        Assert.Equal("b-v2", Read("b.txt"));
        Assert.Equal("c-v2", Read("c.txt"));
        Assert.False(File.Exists(Path.Combine(Out, BevelOutputManifest.PendingFileName)));
        Assert.Equal(3, BevelOutputManifest.Load(Out).Count);
    }

    [Fact]
    public async Task InterruptedBeforeManifest_IsRepaired()
    {
        await using var app = Build();
        var exporter = app.Services.GetRequiredService<BevelStaticExporter>();
        await exporter.ExportAsync(Out, Ct);
        _version = "v2";
        exporter.FailurePoint = (step, _) =>
        {
            if (step == "before-manifest") throw new InvalidOperationException("killed");
        };
        await Assert.ThrowsAsync<InvalidOperationException>(() => exporter.ExportAsync(Out, Ct));
        exporter.FailurePoint = null;
        await exporter.ExportAsync(Out, Ct);
        Assert.Equal("c-v2", Read("c.txt"));
        Assert.False(File.Exists(Path.Combine(Out, BevelOutputManifest.PendingFileName)));
    }

    [Fact]
    public async Task GenuineUserEdit_IsStillRefused_EvenWithAJournal()
    {
        await using var app = Build();
        var exporter = app.Services.GetRequiredService<BevelStaticExporter>();
        await exporter.ExportAsync(Out, Ct);
        _version = "v2";
        exporter.FailurePoint = (step, i) =>
        {
            if (step == "file-committed" && i == 0) throw new InvalidOperationException("killed");
        };
        await Assert.ThrowsAsync<InvalidOperationException>(() => exporter.ExportAsync(Out, Ct));
        exporter.FailurePoint = null;
        File.WriteAllText(Path.Combine(Out, "b.txt"), "hand edited"); // in neither the manifest nor the journal
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => exporter.ExportAsync(Out, Ct));
        Assert.Contains("b.txt", ex.Message);
        Assert.Contains("modified", ex.Message);
        Assert.Equal("hand edited", Read("b.txt"));
    }
}
