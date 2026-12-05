using Bevel.Images;
using Bevel.Images.Internal;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Bevel.Images.Tests;

public class OptionsTests
{
    private static ResolvedImageSettings Resolve(Action<BevelImagesOptions>? c, string path)
    {
        var o = new BevelImagesOptions();
        c?.Invoke(o);
        return new ImageSettingsResolver(o).Resolve(path);
    }

    private static string[] Errs(Action<BevelImagesOptions> c)
    {
        var o = new BevelImagesOptions();
        c(o);
        var r = new ImagesOptionsValidator().Validate(null, o);
        return r.Failures?.ToArray() ?? [];
    }

    private static void AssertBevel130(string[] f, string contains)
    {
        var hit = Assert.Single(f, x => x.Contains(contains, StringComparison.Ordinal));
        Assert.StartsWith("error BEVEL130:", hit);
        Assert.Contains("Help: https://khalidabuhakmeh.github.io/bevel/reference/diagnostics/bevel130/", hit);
    }

    [Fact]
    public void Defaults()
    {
        var s = Resolve(null, "/a.png");
        Assert.False(s.Skip);
        Assert.False(s.Lossless);
        Assert.Equal(80, s.Quality);
        Assert.Equal([480, 960, 1600], s.Widths);
        Assert.Equal("100vw", s.Sizes);
        Assert.Equal(40_000_000, s.MaxSourcePixels);
        Assert.Empty(Errs(_ => { }));
    }

    [Fact]
    public void Widths_sorted_and_deduplicated()
    {
        Assert.Equal([100, 200, 300], Resolve(o => o.Widths = [300, 100, 200], "/a.png").Widths);
        Assert.Equal([100, 200], Resolve(o => o.Rules.Add("**/*.png", r => r.Widths = [200, 100]), "/a.png").Widths);
    }

    [Fact]
    public void Rule_matches_site_relative_glob()
    {
        void C(BevelImagesOptions o) => o.Rules.Add("/posts/**/x.png", r => r.Quality = 50);
        Assert.Equal(50, Resolve(C, "/posts/2024/a/x.png").Quality);
        Assert.Equal(50, Resolve(C, "/posts/x.png").Quality);
        Assert.Equal(50, Resolve(C, "/POSTS/x.PNG").Quality);
        Assert.Equal(50, Resolve(C, "/posts/x.png?v=1#f").Quality);
        Assert.Equal(80, Resolve(C, "/other/x.png").Quality);
        Assert.Equal(80, Resolve(C, "/posts/y.png").Quality);
    }

    [Fact]
    public void Last_match_wins_and_order_matters()
    {
        void AB(BevelImagesOptions o)
        {
            o.Rules.Add("**/*.png", r => r.Quality = 10);
            o.Rules.Add("/posts/**", r => r.Quality = 20);
        }

        void BA(BevelImagesOptions o)
        {
            o.Rules.Add("/posts/**", r => r.Quality = 20);
            o.Rules.Add("**/*.png", r => r.Quality = 10);
        }

        Assert.Equal(20, Resolve(AB, "/posts/a.png").Quality);
        Assert.Equal(10, Resolve(BA, "/posts/a.png").Quality);
        Assert.Equal(10, Resolve(AB, "/img/a.png").Quality);
    }

    [Fact]
    public void Properties_merge_independently()
    {
        var s = Resolve(o =>
        {
            o.Quality = 70;
            o.Rules.Add("**/*.png", r => { r.Quality = 90; r.Lossless = true; });
            o.Rules.Add("/hero/**", r => r.Widths = [1200]);
            o.Rules.Add("/hero/a.png", r => r.Quality = 95);
        }, "/hero/a.png");
        Assert.Equal(95, s.Quality);
        Assert.True(s.Lossless);
        Assert.Equal([1200], s.Widths);
        Assert.False(s.Skip);
    }

    [Fact]
    public void Later_rule_can_undo_skip_and_unset_properties_keep_earlier_values()
    {
        void C(BevelImagesOptions o)
        {
            o.Rules.Add("/icons/**", r => r.Skip = true);
            o.Rules.Add("/icons/keep.png", r => r.Skip = false);
            o.Rules.Add("**", r => r.Lossless = true);
        }

        Assert.True(Resolve(C, "/icons/a.png").Skip);
        Assert.False(Resolve(C, "/icons/keep.png").Skip);
        Assert.True(Resolve(C, "/icons/a.png").Lossless);
    }

    [Fact]
    public void Defaults_lossless_overridable_to_false()
    {
        Assert.False(Resolve(o =>
        {
            o.Lossless = true;
            o.Rules.Add("**", r => r.Lossless = false);
        }, "/a.png").Lossless);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(101)]
    [InlineData(-5)]
    public void Invalid_quality(int q) => AssertBevel130(Errs(o => o.Quality = q), "Quality");

    [Fact]
    public void Valid_quality_bounds()
    {
        Assert.Empty(Errs(o => o.Quality = 1));
        Assert.Empty(Errs(o => o.Quality = 100));
    }

    [Fact]
    public void Invalid_widths()
    {
        AssertBevel130(Errs(o => o.Widths = []), "Widths cannot be empty");
        AssertBevel130(Errs(o => o.Widths = [480, 0]), "entry 0");
        AssertBevel130(Errs(o => o.Widths = [-1]), "entry -1");
        Assert.Empty(Errs(o => o.Widths = [480, 480, 960]));
    }

    [Fact]
    public void Invalid_other_options()
    {
        AssertBevel130(Errs(o => o.Sizes = " "), "Sizes");
        AssertBevel130(Errs(o => o.MaxSourcePixels = 0), "MaxSourcePixels");
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("/")]
    [InlineData("/a/../b.png")]
    [InlineData("https://x.com/a.png")]
    public void Bad_glob(string glob) =>
        AssertBevel130(Errs(o => o.Rules.Add(glob, r => r.Skip = true)), "glob");

    [Fact]
    public void Bad_rule_values_are_reported_with_rule_label()
    {
        var f = Errs(o => o.Rules.Add("/a/**", r => { r.Quality = 0; r.Widths = [10, 0]; }));
        AssertBevel130(f, "Rules[0] ('/a/**') Quality");
        AssertBevel130(f, "Rules[0] ('/a/**') Widths entry 0");
        AssertBevel130(Errs(o => o.Rules.Add("/a/**", r => r.Widths = [])), "Widths cannot be empty");
    }

    [Fact]
    public void All_errors_reported_together()
    {
        var f = Errs(o => { o.Quality = 0; o.Widths = []; o.MaxSourcePixels = -1; });
        Assert.Equal(3, f.Length);
        Assert.All(f, x => Assert.Contains("BEVEL130", x));
    }

    [Fact]
    public void Diagnostic_codes_are_reserved()
    {
        Assert.Equal(["BEVEL130", "BEVEL131", "BEVEL132", "BEVEL133", "BEVEL134", "BEVEL135"],
            new[]
            {
                Diagnostics.InvalidOptions, Diagnostics.SourceUnresolved, Diagnostics.SourceTooLarge,
                Diagnostics.EncodeFailed, Diagnostics.VariantConflict, Diagnostics.VariantPathCollision
            });
        Assert.Equal(135, Diagnostics.EventFor("BEVEL135").Id);
    }

    [Fact]
    public void AddBevelImages_is_idempotent_and_applies_callbacks_in_order()
    {
        var s = new ServiceCollection();
        s.AddBevelImages(o => { o.Quality = 60; o.Rules.Add("/a/**", r => r.Skip = true); });
        s.AddBevelImages();
        s.AddBevelImages(o => { o.Quality = 70; o.Rules.Add("/b/**", r => r.Lossless = true); });
        Assert.Single(s, d => d.ServiceType == typeof(IValidateOptions<BevelImagesOptions>));
        Assert.Single(s, d => d.ServiceType == typeof(ImageSettingsResolver));

        using var sp = s.BuildServiceProvider();
        var o = sp.GetRequiredService<IOptions<BevelImagesOptions>>().Value;
        Assert.Equal(70, o.Quality);
        Assert.Equal(2, o.Rules.Count);
        var r = sp.GetRequiredService<ImageSettingsResolver>();
        Assert.True(r.Resolve("/a/x.png").Skip);
        Assert.True(r.Resolve("/b/x.png").Lossless);
    }

    [Fact]
    public void Invalid_options_throw_BEVEL130_on_access_and_register_ValidateOnStart()
    {
        var s = new ServiceCollection();
        s.AddBevelImages(o => o.Quality = 0);
        using var sp = s.BuildServiceProvider();
        var ex = Assert.Throws<OptionsValidationException>(() => sp.GetRequiredService<IOptions<BevelImagesOptions>>().Value);
        Assert.Contains("BEVEL130", ex.Message);
        Assert.Contains(s, d => d.ServiceType.Name.Contains("StartupValidator", StringComparison.Ordinal)
                                || d.ImplementationType?.Name.Contains("StartupValidator", StringComparison.Ordinal) == true);
    }

    [Fact]
    public void Duplicate_widths_accepted_and_normalized_through_registered_options()
    {
        var s = new ServiceCollection();
        s.AddBevelImages(o =>
        {
            o.Widths = [960, 480, 960, 480, 1600];
            o.Rules.Add("/a/**", r => r.Widths = [300, 100, 300, 100]);
        });
        using var sp = s.BuildServiceProvider();
        _ = sp.GetRequiredService<IOptions<BevelImagesOptions>>().Value; // validation passes
        var r = sp.GetRequiredService<ImageSettingsResolver>();
        Assert.Equal([480, 960, 1600], r.Resolve("/x.png").Widths);
        Assert.Equal([100, 300], r.Resolve("/a/x.png").Widths);
    }

    [Fact]
    public void Markdown_options_have_the_documented_defaults()
    {
        var o = new BevelImagesOptions();
        Assert.True(o.ProcessMarkdownImages);
        Assert.Null(o.MarkdownSizes);
        Assert.Empty(Errs(_ => { }));
        Assert.Null(new BevelImageRule().Sizes);
    }

    [Fact]
    public void Sizes_precedence_default_then_MarkdownSizes_then_rule()
    {
        // Component images ignore MarkdownSizes; Markdown images use MarkdownSizes ?? Sizes.
        void Configure(BevelImagesOptions o)
        {
            o.Sizes = "100vw";
            o.MarkdownSizes = "48rem";
        }

        var o = new BevelImagesOptions();
        Configure(o);
        var plain = new ImageSettingsResolver(o);
        Assert.Equal("100vw", plain.Resolve("/a.png").Sizes);
        Assert.Equal("48rem", plain.Resolve("/a.png", markdown: true).Sizes);

        var unset = new ImageSettingsResolver(new BevelImagesOptions { Sizes = "70vw" });
        Assert.Equal("70vw", unset.Resolve("/a.png", markdown: true).Sizes); // MarkdownSizes null falls back
    }

    [Fact]
    public void Rule_sizes_beat_MarkdownSizes_and_Sizes_with_last_match_winning()
    {
        var o = new BevelImagesOptions { Sizes = "100vw", MarkdownSizes = "48rem" };
        o.Rules.Add("/posts/**", r => r.Sizes = "50vw");
        o.Rules.Add("/posts/wide/**", r => r.Sizes = "90vw");
        o.Rules.Add("/posts/q/**", r => r.Quality = 50); // sets no Sizes: keeps the earlier rule's value
        var r = new ImageSettingsResolver(o);

        Assert.Equal("50vw", r.Resolve("/posts/a.png").Sizes);
        Assert.Equal("50vw", r.Resolve("/posts/a.png", markdown: true).Sizes); // both rule and MarkdownSizes set: rule wins
        Assert.Equal("90vw", r.Resolve("/posts/wide/a.png", markdown: true).Sizes);
        Assert.Equal("50vw", r.Resolve("/posts/q/a.png").Sizes);
        Assert.Equal("100vw", r.Resolve("/other.png").Sizes);
        Assert.Equal("48rem", r.Resolve("/other.png", markdown: true).Sizes);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Empty_or_whitespace_sizes_fail_with_BEVEL130(string bad)
    {
        AssertBevel130(Errs(o => o.Sizes = bad), "Sizes cannot be empty");
        AssertBevel130(Errs(o => o.MarkdownSizes = bad), "MarkdownSizes");
        AssertBevel130(Errs(o => o.Rules.Add("/a/**", r => r.Sizes = bad)), "Rules[0]");
        Assert.Empty(Errs(o => o.MarkdownSizes = null));
        Assert.Empty(Errs(o => o.Rules.Add("/a/**", r => r.Sizes = "50vw")));
    }
}
