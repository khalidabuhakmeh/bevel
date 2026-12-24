using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.Extensions.DependencyInjection;

namespace Bevel.Images.Tests;

public sealed class AssetFingerprintingTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "bevel-img-fp-" + Guid.NewGuid().ToString("N"));

    public AssetFingerprintingTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "wwwroot", "pics"));
        File.Copy(Fixture("baseline.jpg"), Path.Combine(_root, "wwwroot", "pics", "baseline.jpg"));
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_root)) Directory.Delete(_root, true);
        }
        catch (IOException)
        {
        }
    }

    private string Dist => Path.Combine(_root, "dist");

    private static string Fixture(string name)
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !Directory.Exists(Path.Combine(dir, "tests", "Fixtures", "Images")))
            dir = Path.GetDirectoryName(dir);
        return Path.Combine(dir!, "tests", "Fixtures", "Images", name);
    }

    private sealed class SamplePage : ComponentBase
    {
        protected override void BuildRenderTree(RenderTreeBuilder b)
        {
            b.OpenComponent<BevelImage>(0);
            b.AddComponentParameter(1, nameof(BevelImage.Src), "/pics/baseline.jpg");
            b.AddComponentParameter(2, nameof(BevelImage.Alt), "photo");
            b.CloseComponent();
        }
    }

    [Fact]
    public async Task WebPVariants_AreNotDoubleHashed_AndFallbackFollowsInclude()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = _root });
        builder.Services.AddBevel(o =>
        {
            o.ExportOnStart = false;
            o.OutputPath = Dist;
            o.Fingerprinting.Enabled = true;
            o.Fingerprinting.Include.Add("**/*.jpg");
        });
        builder.Services.AddBevelImages();
        await using var app = builder.Build();
        app.MapStatic<SamplePage>("/");
        await app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken);

        var html = File.ReadAllText(Path.Combine(Dist, "index.html"));
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(Dist, ".bevel-output.json")));
        var fp = doc.RootElement.GetProperty("fingerprints").EnumerateObject()
            .ToDictionary(p => p.Name, p => p.Value.GetString()!);

        Assert.True(fp.TryGetValue("/pics/baseline.jpg", out var hashedFallback));
        Assert.Contains($"src=\"{hashedFallback}\"", html);

        var webps = Directory.GetFiles(Dist, "*.webp", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(Dist, f).Replace('\\', '/'))
            .ToArray();
        Assert.NotEmpty(webps);
        foreach (var w in webps)
        {
            // Single hash format: {name}.{width}w.{hash8}.webp (no second hash segment).
            Assert.Matches(@"^pics/baseline\.\d+w\.[0-9a-f]{8}\.webp$", w);
            Assert.False(fp.ContainsKey("/" + w));
        }

        var srcset = Regex.Match(html, "srcset=\"([^\"]+)\"").Groups[1].Value;
        Assert.DoesNotMatch(@"\.[0-9a-f]{8}\.[0-9a-f]{8}\.webp", srcset);
    }
}
