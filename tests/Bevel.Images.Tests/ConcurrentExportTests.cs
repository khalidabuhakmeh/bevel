using System.Text.RegularExpressions;
using Bevel.Images.Internal;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.Extensions.DependencyInjection;

namespace Bevel.Images.Tests;

/// <summary>
/// Two exports at once in one host (different output directories, different images) must stay isolated: each output
/// contains exactly its own variants and each page's srcset points at files in its own output.
/// </summary>
public sealed class ConcurrentExportTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "bevel-imgc-" + Guid.NewGuid().ToString("N"));

    public ConcurrentExportTests()
    {
        var pics = Path.Combine(_root, "wwwroot", "pics");
        Directory.CreateDirectory(pics);
        var fixtures = Path.Combine(GoldenImage.RepoRoot, "tests", "Fixtures", "Images");
        File.Copy(Path.Combine(fixtures, "baseline.jpg"), Path.Combine(pics, "baseline.jpg"));
        File.Copy(Path.Combine(fixtures, "progressive.jpg"), Path.Combine(pics, "progressive.jpg"));
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    /// <summary>Which image the export running in the current async flow renders (flows into the parallel page renders).</summary>
    private sealed class Current
    {
        public readonly AsyncLocal<string?> Src = new();
    }

    private abstract class Page : ComponentBase
    {
        [Inject] private Current Cur { get; set; } = null!;

        protected override void BuildRenderTree(RenderTreeBuilder b)
        {
            b.OpenComponent<BevelImage>(0);
            b.AddComponentParameter(1, nameof(BevelImage.Src), Cur.Src.Value ?? "/pics/baseline.jpg");
            b.AddComponentParameter(2, nameof(BevelImage.Alt), "");
            b.CloseComponent();
        }
    }

    private sealed class P1 : Page { }
    private sealed class P2 : Page { }

    /// <summary>Real encoder; the first encode of baseline.jpg parks until released, so export A stalls between "its render started" and "its variants recorded".</summary>
    private sealed class GatedEncoder : IImageEncoder
    {
        private readonly MeziantouImageEncoder _inner = new();
        public volatile bool Gated;
        public readonly TaskCompletionSource Entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly TaskCompletionSource Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public string EncoderVersion => _inner.EncoderVersion;

        public Task<ImageProbe> ProbeAsync(Stream source, string? fileName = null, CancellationToken cancellationToken = default) =>
            _inner.ProbeAsync(source, fileName, cancellationToken);

        public async Task<EncodeResult> EncodeAsync(Stream source, VariantSpec spec, Stream output, string? fileName = null,
            CancellationToken cancellationToken = default)
        {
            if (Gated && fileName?.EndsWith("baseline.jpg", StringComparison.Ordinal) == true)
            {
                Entered.TrySetResult();
                await Release.Task.WaitAsync(TimeSpan.FromSeconds(60), cancellationToken);
            }

            return await _inner.EncodeAsync(source, spec, output, fileName, cancellationToken);
        }
    }

    private WebApplication Build(Current cur, GatedEncoder encoder)
    {
        // Each test uses its own obj cache under _root, so the gated encode really runs.
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = _root });
        builder.Services.AddBevel(o => { o.ExportOnStart = false; o.OutputPath = Path.Combine(_root, "dist-default"); });
        builder.Services.AddSingleton(cur);
        builder.Services.AddSingleton<IImageEncoder>(encoder);
        builder.Services.AddBevelImages();
        var app = builder.Build();
        app.MapStatic<P1>("/p1");
        app.MapStatic<P2>("/p2");
        return app;
    }

    private string Dist(string name) => Path.Combine(_root, name);

    private Task ExportAs(WebApplication app, Current cur, string src, string outDir) => Task.Run(() =>
    {
        cur.Src.Value = src; // set inside this flow only
        return app.ExportStaticSiteAsync(Dist(outDir), TestContext.Current.CancellationToken);
    });

    private static string[] Variants(string dir) =>
        Directory.GetFiles(dir, "*.webp", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(dir, f).Replace('\\', '/')).Order(StringComparer.Ordinal).ToArray();

    private void AssertOwnOutput(string outDir, string imageName)
    {
        var dir = Dist(outDir);
        var variants = Variants(dir);
        Assert.NotEmpty(variants);
        Assert.All(variants, v => Assert.StartsWith($"pics/{imageName}.", v));
        var manifest = File.ReadAllText(Path.Combine(dir, ".bevel-output.json"));
        Assert.All(variants, v => Assert.Contains(v, manifest));
        var listed = Regex.Matches(manifest, @"""(pics/[^""]+\.webp)""").Select(m => m.Groups[1].Value).Distinct().Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(variants, listed); // the manifest lists exactly this output's variants

        foreach (var page in new[] { "p1", "p2" })
        {
            var html = File.ReadAllText(Path.Combine(dir, page, "index.html"));
            var urls = Regex.Match(html, "srcset=\"([^\"]+)\"").Groups[1].Value.Split(',')
                .Select(c => c.Trim().Split(' ')[0].TrimStart('/')).Order(StringComparer.Ordinal).ToArray();
            Assert.Equal(variants, urls); // every srcset URL exists here, and every written variant is referenced
        }
    }

    [Fact]
    public async Task ExportsInterleavedDeterministicallyStayIsolated()
    {
        var cur = new Current();
        var encoder = new GatedEncoder { Gated = true };
        await using var app = Build(cur, encoder);

        var a = ExportAs(app, cur, "/pics/baseline.jpg", "dist-a"); // stalls inside its render
        await encoder.Entered.Task.WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken);
        Assert.False(a.IsCompleted);

        await ExportAs(app, cur, "/pics/progressive.jpg", "dist-b"); // B renders, records, snapshots and commits entirely while A is stalled
        AssertOwnOutput("dist-b", "progressive");

        encoder.Release.SetResult();
        await a;
        AssertOwnOutput("dist-a", "baseline");
        AssertOwnOutput("dist-b", "progressive"); // A finishing did not touch B
        Assert.Equal(0, app.Services.GetRequiredService<ImageRequirementCollector>().TotalCount);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task ParallelExportsStayIsolated(int round)
    {
        var cur = new Current();
        await using var app = Build(cur, new GatedEncoder());
        var a = ExportAs(app, cur, "/pics/baseline.jpg", $"dist-a{round}");
        var b = ExportAs(app, cur, "/pics/progressive.jpg", $"dist-b{round}");
        await Task.WhenAll(a, b);
        AssertOwnOutput($"dist-a{round}", "baseline");
        AssertOwnOutput($"dist-b{round}", "progressive");
        Assert.Equal(0, app.Services.GetRequiredService<ImageRequirementCollector>().TotalCount);
    }
}
