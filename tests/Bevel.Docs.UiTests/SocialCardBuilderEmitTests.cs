using System.Text;
using System.Text.RegularExpressions;
using Bevel.SocialCards.Tests;

namespace Bevel.Docs.UiTests;

/// <summary>Skips (or fails when BEVEL_UI_TESTS_REQUIRED=1) without Chromium.</summary>
[Collection(DocsSiteCollection.Name)]
[Trait("Category", "UI")]
public abstract class EmittedTestBase : IAsyncLifetime
{
    protected EmittedTestBase(EmittedFixtureSet fixture, DocsSiteFixture site)
    {
        Fixture = fixture;
        fixture.Bind(site);
    }

    protected EmittedFixtureSet Fixture { get; }

    public ValueTask InitializeAsync()
    {
        BrowserAvailability.EnsureOrSkip();
        return ValueTask.CompletedTask;
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}

/// <summary>
/// The builder's emitted files compile against Bevel.SocialCards (project reference) and render with the real engine.
/// All configs share one fixture project (tests/Bevel.SocialCards.BuilderFixtures) built once per run.
/// Snapshots: tests/Bevel.Docs.UiTests/Snapshots/*.txt; regenerate with BEVEL_UPDATE_BUILDER_SNAPSHOTS=1.
/// </summary>
public sealed class SocialCardBuilderEmitTests(EmittedFixtureSet fixture, DocsSiteFixture site) : EmittedTestBase(fixture, site)
{
    public const string UpdateEnvVar = "BEVEL_UPDATE_BUILDER_SNAPSHOTS";
    private static readonly Regex Forbidden = new(@"BEVEL10[1-4]|BEVEL10[7-9]", RegexOptions.Compiled);

    [Fact]
    public async Task Fixture_project_builds_without_warnings_or_errors()
    {
        var set = await Fixture.GetAsync();
        Assert.True(set.BuildExitCode == 0, "dotnet build failed:\n" + set.BuildOutput);
        Assert.DoesNotMatch(new Regex(@"warning [A-Za-z]+\d+"), set.BuildOutput);
    }

    [Theory]
    [MemberData(nameof(BuilderConfigs.Ids), MemberType = typeof(BuilderConfigs))]
    public async Task Emitted_code_renders_a_1200x630_non_blank_png_with_no_diagnostics(string id)
    {
        var set = await Fixture.GetAsync();
        Assert.True(set.BuildExitCode == 0, "fixture build failed:\n" + set.BuildOutput);
        var c = set.Configs[id];
        Assert.True(c.Error is null, "render failed:\n" + c.Error);
        Assert.DoesNotContain(c.LogLines, l => Forbidden.IsMatch(l));
        Assert.DoesNotContain(c.LogLines, l => l.StartsWith("Error|", StringComparison.Ordinal) || l.StartsWith("Critical|", StringComparison.Ordinal));

        Assert.NotNull(c.EnginePng);
        var (w, h, rgba) = GoldenImage.Decode(c.EnginePng!);
        Assert.Equal((1200, 630), (w, h));
        var colors = new HashSet<uint>();
        for (var i = 0; i < rgba.Length && colors.Count < 8; i += 4 * 37) colors.Add(BitConverter.ToUInt32(rgba, i));
        Assert.True(colors.Count >= 4, $"{id}: PNG looks blank ({colors.Count} distinct sampled colors).");
    }

    [Fact]
    public async Task Named_template_configs_emit_matching_class_registration_and_mapping()
    {
        var set = await Fixture.GetAsync();
        var coll = set.Configs["named_template_collection"];
        Assert.Equal("LaunchCard.razor", coll.RazorFileName);
        Assert.Contains("o.AddTemplate<LaunchCard>(\"launch\");", coll.Outputs["program"]);
        Assert.Contains("MapSocialCards<Post>", coll.Outputs["mapping"]);
        Assert.Contains(".UseTemplate<LaunchCard>()", coll.Outputs["mapping"]);
        Assert.Contains("template: launch", coll.Outputs["yaml"]);

        var single = set.Configs["named_template_single_class"];
        Assert.Equal("PromoCard.razor", single.RazorFileName);
        Assert.Contains("MapSocialCard(\"/cards/home.png\"", single.Outputs["mapping"]);
        Assert.Contains(".UseTemplate<PromoCard>()", single.Outputs["mapping"]);
    }

    [Theory]
    [MemberData(nameof(BuilderConfigs.Ids), MemberType = typeof(BuilderConfigs))]
    public async Task Emitted_files_match_the_committed_snapshot(string id)
    {
        var set = await Fixture.GetAsync();
        var c = set.Configs[id];
        var sb = new StringBuilder();
        sb.Append("# file: ").Append(c.RazorFileName).Append('\n');
        var css = c.Outputs["css"];
        // The package base CSS and template are guarded by the bundle tests; snapshot what the builder adds.
        var marker = css.IndexOf("/* Builder settings:", StringComparison.Ordinal);
        Assert.True(marker >= 0, "builder block missing from css");
        sb.Append("# social-card.css (builder block onwards)\n").Append(css[marker..]);
        foreach (var key in new[] { "fontFace", "program", "mapping", "meta", "yaml" })
            sb.Append("\n# ").Append(key).Append('\n').Append(c.Outputs[key]);
        var actual = sb.ToString().ReplaceLineEndings("\n");

        var path = Path.Combine(DocsSiteFixture.RepoRoot, "tests", "Bevel.Docs.UiTests", "Snapshots", id + ".txt");
        if (Environment.GetEnvironmentVariable(UpdateEnvVar) == "1")
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await File.WriteAllTextAsync(path, actual, TestContext.Current.CancellationToken);
            return;
        }

        Assert.True(File.Exists(path), $"Snapshot {path} missing. Run with {UpdateEnvVar}=1.");
        Assert.Equal((await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken)).ReplaceLineEndings("\n"), actual);
    }
}
