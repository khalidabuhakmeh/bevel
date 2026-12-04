using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Bevel.Tests.DevTools;

public sealed class LastExportTests
{
    private static LastExportSummary Summary(string? hash = "abc1234", string? output = "out") =>
        new(1, DateTimeOffset.Parse("2026-01-02T03:04:05Z"), 3, 1, 0, 2048, 9, 2, hash, 120, output);

    private static (LastExportSummaryStep Step, BevelExportContext Ctx) Make(DevToolsTestHost host, string outDir)
    {
        var step = ActivatorUtilities.CreateInstance<LastExportSummaryStep>(host.Services);
        var result = new BevelExportResult(outDir, [], 0, TimeSpan.FromMilliseconds(5));
        return (step, new BevelExportContext(outDir, "", null, ["/", "/a"], result, host.Services));
    }

    private static string FilePath(DevToolsTestHost host) =>
        Path.Combine(host.Root, "obj", "bevel", "last-export.json");

    [Fact]
    public async Task Step_writes_file_under_obj_bevel_not_in_output_and_no_absolute_paths()
    {
        await using var host = await DevToolsTestHost.StartAsync(panels: []);
        var outDir = Path.Combine(host.Root, "out");
        Directory.CreateDirectory(outDir);
        var (step, ctx) = Make(host, outDir);
        await step.RunAsync(ctx, TestContext.Current.CancellationToken);

        Assert.True(File.Exists(FilePath(host)));
        Assert.Empty(Directory.GetFiles(outDir, "*", SearchOption.AllDirectories));
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(FilePath(host))!, "*.tmp"));
        var text = await File.ReadAllTextAsync(FilePath(host), TestContext.Current.CancellationToken);
        Assert.DoesNotContain(host.Root, text);
        var json = JsonDocument.Parse(text).RootElement;
        Assert.Equal(1, json.GetProperty("schemaVersion").GetInt32());
        Assert.Equal("out", json.GetProperty("outputDirectory").GetString());
        Assert.Equal(2, json.GetProperty("routeCount").GetInt32());
        foreach (var k in new[] { "finishedAt", "written", "unchanged", "deleted", "totalBytes", "warningsCount", "durationMs" })
            Assert.True(json.TryGetProperty(k, out _), k);
    }

    [Fact]
    public async Task Step_omits_output_directory_outside_content_root_and_overwrites_atomically()
    {
        await using var host = await DevToolsTestHost.StartAsync(panels: []);
        var outside = Path.Combine(Path.GetTempPath(), "bevel-outside-" + Guid.NewGuid().ToString("N"));
        var (step, ctx) = Make(host, outside);
        await step.RunAsync(ctx, TestContext.Current.CancellationToken);
        await step.RunAsync(ctx, TestContext.Current.CancellationToken);
        var json = JsonDocument.Parse(await File.ReadAllTextAsync(FilePath(host), TestContext.Current.CancellationToken)).RootElement;
        Assert.False(json.TryGetProperty("outputDirectory", out var v) && v.ValueKind == JsonValueKind.String);
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(FilePath(host))!, "*.tmp"));
    }

    [Fact]
    public async Task Step_never_throws_when_location_is_blocked_or_inside_output()
    {
        await using var host = await DevToolsTestHost.StartAsync(panels: []);
        // obj is a file: cannot create obj/bevel.
        await File.WriteAllTextAsync(Path.Combine(host.Root, "obj"), "x", TestContext.Current.CancellationToken);
        var (step, ctx) = Make(host, Path.Combine(host.Root, "out"));
        await step.RunAsync(ctx, TestContext.Current.CancellationToken);
        Assert.False(File.Exists(FilePath(host)));

        // Output directory is the content root: obj/bevel would be inside the output.
        File.Delete(Path.Combine(host.Root, "obj"));
        var (step2, ctx2) = Make(host, host.Root);
        await step2.RunAsync(ctx2, TestContext.Current.CancellationToken);
        Assert.False(File.Exists(FilePath(host)));
    }

    [Fact]
    public async Task Step_refuses_symlinked_path_component()
    {
        if (OperatingSystem.IsWindows()) return;
        await using var host = await DevToolsTestHost.StartAsync(panels: []);
        var target = Path.Combine(Path.GetTempPath(), "bevel-link-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(target);
        try
        {
            Directory.CreateSymbolicLink(Path.Combine(host.Root, "obj"), target);
            var (step, ctx) = Make(host, Path.Combine(host.Root, "out"));
            await step.RunAsync(ctx, TestContext.Current.CancellationToken);
            Assert.Empty(Directory.GetFileSystemEntries(target));
        }
        finally
        {
            Directory.Delete(target, true);
        }
    }

    [Fact]
    public async Task Panel_unavailable_without_file_then_last_export_after_step()
    {
        await using var host = await DevToolsTestHost.StartAsync(panels: [], corePanels: true);
        var none = await host.SendAsync("/_bevel/api/v1/panels/bevel.export");
        var p = none.Json.GetProperty("panels")[0];
        Assert.Equal("unavailable", p.GetProperty("status").GetString());
        Assert.Contains("--bevel-build", none.Body);

        var (step, ctx) = Make(host, Path.Combine(host.Root, "out"));
        await step.RunAsync(ctx, TestContext.Current.CancellationToken);
        var r = await host.SendAsync("/_bevel/api/v1/panels/bevel.export");
        var q = r.Json.GetProperty("panels")[0];
        Assert.Equal("lastExport", q.GetProperty("freshness").GetString());
        Assert.NotEqual(JsonValueKind.Null, q.GetProperty("asOf").ValueKind);
        Assert.DoesNotContain(host.Root, r.Body);
    }

    [Fact]
    public void Panel_shows_stale_badge_only_when_hash_differs()
    {
        Assert.Contains("stale", System.Text.Json.JsonSerializer.Serialize(LastExportPanel.Build(Summary("abc1234"), "def5678").Blocks));
        var same = LastExportPanel.Build(Summary("abc1234"), "ABC1234");
        Assert.DoesNotContain("stale", System.Text.Json.JsonSerializer.Serialize(same.Blocks));
        Assert.Equal(DevToolsPanelStatus.Ok, same.Status);
        Assert.Equal(DevToolsPanelStatus.Warning, LastExportPanel.Build(Summary("abc1234"), "def5678").Status);
        Assert.Equal(DevToolsPanelStatus.Ok, LastExportPanel.Build(Summary(null), "def5678").Status);
        Assert.Equal(DevToolsPanelStatus.Ok, LastExportPanel.Build(Summary("abc1234"), null).Status);
    }

    [Fact]
    public void Panel_drops_absolute_or_escaping_output_paths()
    {
        foreach (var bad in new[] { "/etc/x", "../x", "a/../b" })
            Assert.DoesNotContain("Output",
                System.Text.Json.JsonSerializer.Serialize(LastExportPanel.Build(Summary(output: bad), null).Blocks));
    }
}
