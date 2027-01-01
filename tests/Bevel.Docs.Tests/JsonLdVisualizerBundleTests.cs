using System.Text.Json;
using System.Text.RegularExpressions;
using Bevel.Docs.Data;
using Bevel.StructuredData.Internal;

namespace Bevel.Docs.Tests;

public sealed class JsonLdVisualizerBundleTests
{
    private static readonly string Root = RepoRoot();
    private static readonly JsonLdVisualizerBundle Bundle = Load();

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "Bevel"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repo root not found");
    }

    private static JsonLdVisualizerBundle Load()
        => new JsonLdVisualizerLoader()
            .LoadAsync(new BevelLoadContext(Path.Combine(Root, "docs", "Bevel.Docs"))).GetAwaiter().GetResult();

    [Fact]
    public void Guidance_metadata_matches_Bevel_StructuredData_exactly()
    {
        Assert.Equal(GoogleGuidance.CheckedOn, Bundle.CheckedOn);

        var nodeRules = Bundle.Rules.Where(static r => r.Scope == "node").ToList();
        Assert.Equal(GoogleGuidance.Types.Select(static g => g.Key), nodeRules.Select(static r => r.Key));
        for (var i = 0; i < GoogleGuidance.Types.Length; i++)
        {
            var expected = GoogleGuidance.Types[i];
            var actual = nodeRules[i];
            Assert.Equal(expected.Names, actual.Names);
            Assert.Equal(expected.Required, actual.Required);
            Assert.Equal(expected.Recommended, actual.Recommended);
            Assert.Equal(expected.DocUrl, actual.DocUrl);
            Assert.Equal(expected.GoogleType, actual.GoogleType);
        }

        Assert.Contains(Bundle.Rules, static r => r.Scope == "productOffer");
        Assert.Contains(Bundle.Rules, static r => r.Scope == "eventOffer");
        Assert.Contains(Bundle.Rules, static r => r.Scope == "merchantListing");
        Assert.Contains(Bundle.Rules, static r => r.Scope == "merchantOffer");
    }

    [Fact]
    public void All_five_presets_exist_and_clean_presets_pass_JsonLdDocumentRules()
    {
        Assert.Equal(["blog-post", "product-commerce", "event", "profile-page", "broken-example"],
            Bundle.Presets.Select(static p => p.Id));

        var checker = new JsonLdDocumentRules();
        foreach (var preset in Bundle.Presets.Where(static p => !p.HasIntentionalIssues))
        {
            Assert.False(preset.IsHtml, $"{preset.Id} should be raw JSON-LD.");
            using var doc = JsonDocument.Parse(preset.Input);
            var issues = checker.Check(doc.RootElement).ToList();
            Assert.True(issues.Count == 0,
                $"Preset '{preset.Id}' produced unexpected issues:\n" + string.Join("\n", issues.Select(i => $"{i.Code}: {i.Message}")));
        }
    }

    [Fact]
    public void Broken_preset_is_html_with_multiple_blocks_and_intentional_hazards()
    {
        var broken = Bundle.Presets.Single(static p => p.Id == "broken-example");
        Assert.True(broken.IsHtml);
        Assert.True(broken.HasIntentionalIssues);

        var openTags = Regex.Matches(broken.Input, @"<script\s+type=""application/ld\+json"">", RegexOptions.IgnoreCase);
        Assert.Equal(2, openTags.Count);
        Assert.Contains("</script>", broken.Input.Split('\n').First(l => l.Contains("description")));
        Assert.Contains("#missing-author", broken.Input);
    }
}
