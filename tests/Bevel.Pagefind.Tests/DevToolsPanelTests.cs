using Bevel.Pagefind.Internal;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Xunit;

namespace Bevel.Pagefind.Tests;

public sealed class DevToolsPanelTests : IDisposable
{
    private sealed class Env(string root) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Development";
        public string ApplicationName { get; set; } = "t";
        public string ContentRootPath { get; set; } = root;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private readonly string _root = Directory.CreateTempSubdirectory("pfpanel").FullName;

    public void Dispose() => Directory.Delete(_root, true);

    private PagefindDevToolsPanel Panel(string dir = "obj/bevel/pagefind-dev", DateTimeOffset? now = null) =>
        new(Options.Create(new BevelPagefindOptions { DevIndexDirectory = dir }), new Env(_root), new Fixed(now ?? DateTimeOffset.Parse("2026-01-02T00:00:00Z")));

    private sealed class Fixed(DateTimeOffset now) : TimeProvider { public override DateTimeOffset GetUtcNow() => now; }

    private static DevToolsContext Ctx(string? path) => new() { PagePath = path, Services = new ServiceCollection().BuildServiceProvider() };

    private void Seed(string? meta, string? entry = null)
    {
        var dir = Path.Combine(_root, "obj/bevel/pagefind-dev");
        Directory.CreateDirectory(dir);
        if (meta is not null) File.WriteAllText(dir + ".json", meta);
        if (entry is not null) File.WriteAllText(Path.Combine(dir, "pagefind-entry.json"), entry);
    }

    [Fact]
    public void Id_valid_and_registered()
    {
        Assert.True(DevToolsPanelId.IsValid(Panel().Id));
        var sp = new ServiceCollection().AddSingleton<IHostEnvironment>(new Env("/x")).AddBevelPagefind().BuildServiceProvider();
        Assert.Contains(sp.GetServices<IBevelDevToolsPanel>(), p => p.Id == "pagefind.index");
    }

    [Fact]
    public async Task Missing_index_is_unavailable_with_hint_and_relative_path()
    {
        var r = await Panel().GetAsync(Ctx(null), TestContext.Current.CancellationToken);
        Assert.Equal(DevToolsPanelStatus.Unavailable, r.Status);
        var text = ((DevToolsTextBlock)r.Blocks.Single()).Text;
        Assert.Contains("--bevel-build --bevel-out obj/bevel/site-preview", text);
        Assert.Contains("obj/bevel/pagefind-dev", text);
        Assert.DoesNotContain(_root, text);
    }

    [Fact]
    public async Task Invalid_directory_is_unavailable_without_leaking()
    {
        var r = await Panel("../../secret").GetAsync(Ctx(null), TestContext.Current.CancellationToken);
        Assert.Equal(DevToolsPanelStatus.Unavailable, r.Status);
        Assert.DoesNotContain("secret", ((DevToolsTextBlock)r.Blocks.Single()).Text);
    }

    [Fact]
    public async Task Present_index_reports_metadata()
    {
        Seed("""{"builtAt":"2026-01-01T00:00:00.0000000Z","pagefindVersion":"1.4.0","trust":"pinned"}""",
            """{"languages":{"en":{"page_count":12},"fr":{"page_count":3}}}""");
        var r = await Panel().GetAsync(Ctx(null), TestContext.Current.CancellationToken);
        Assert.Equal(DevToolsPanelStatus.Ok, r.Status);
        Assert.Equal(DevToolsFreshness.LastExport, r.Freshness);
        Assert.Equal(DateTimeOffset.Parse("2026-01-01T00:00:00Z"), r.AsOf);
        var kv = r.Blocks.OfType<DevToolsKeyValueBlock>().Single();
        Assert.Contains(kv.Rows, x => x is { Label: "Age", Value: "1 d" });
        Assert.Contains(kv.Rows, x => x is { Label: "Pagefind version", Value: "1.4.0" });
        Assert.Contains(kv.Rows, x => x is { Label: "Indexed pages", Value: "15" });
        Assert.Contains(kv.Rows, x => x is { Label: "Directory", Value: "obj/bevel/pagefind-dev" });
        Assert.DoesNotContain(_root, string.Concat(kv.Rows.Select(x => x.Value)));
    }

    [Fact]
    public async Task Page_scope_notes_membership_not_determined()
    {
        Seed("""{"builtAt":"2026-01-01T00:00:00Z"}""");
        var r = await Panel().GetAsync(Ctx("/posts/a"), TestContext.Current.CancellationToken);
        Assert.Contains(r.Blocks.OfType<DevToolsTextBlock>(), t => t.Text.Contains("not determined"));
        var site = await Panel().GetAsync(Ctx(null), TestContext.Current.CancellationToken);
        Assert.DoesNotContain(site.Blocks.OfType<DevToolsTextBlock>(), t => t.Text.Contains("not determined"));
    }

    [Fact]
    public async Task Hostile_or_corrupt_metadata_is_sanitized()
    {
        Seed("""{"builtAt":"nope","pagefindVersion":"1\n\u202E http://u:p@evil/x?k=SECRET","trust":"a\u0007b"}""", "{not json");
        var r = await Panel().GetAsync(Ctx(null), TestContext.Current.CancellationToken);
        Assert.Equal(DevToolsPanelStatus.Warning, r.Status);
        Assert.Null(r.AsOf);
        var text = string.Concat(r.Blocks.OfType<DevToolsKeyValueBlock>().Single().Rows.Select(x => x.Value));
        Assert.DoesNotContain("SECRET", text);
        Assert.DoesNotContain('\u202E', text);
        Assert.DoesNotContain('\u0007', text);
    }

    [Fact]
    public async Task Garbage_metadata_does_not_throw()
    {
        Seed("not json at all");
        var r = await Panel().GetAsync(Ctx(null), TestContext.Current.CancellationToken);
        Assert.Equal(DevToolsPanelStatus.Warning, r.Status);
    }
}
