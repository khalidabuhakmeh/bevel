namespace Bevel.SocialCards.Tests;

public sealed class GoldenImageTests
{
    private static byte[] Golden(string n) => File.ReadAllBytes(GoldenImage.GoldenPath(RepoPaths.GoldensDirectory, n));

    [Fact]
    public void Identical_bytes_are_exact_match()
    {
        var r = GoldenImage.Compare(Golden("card-latin"), Golden("card-latin"));
        Assert.True(r.ExactMatch);
        Assert.True(r.WithinTolerance);
    }

    [Fact]
    public void Different_cards_exceed_tolerance_and_produce_diff_png()
    {
        var a = Golden("card-latin");
        var b = Golden("card-japanese");
        var r = GoldenImage.Compare(a, b);
        Assert.False(r.ExactMatch);
        Assert.False(r.WithinTolerance);
        Assert.True(r.DifferingPixelFraction > GoldenImage.DefaultMaxDifferingFraction);
        var diff = GoldenImage.Diff(a, b, GoldenImage.DefaultMaxChannelDelta);
        Assert.NotNull(diff);
        var (w, h, _) = GoldenImage.Decode(diff);
        Assert.Equal((1200, 630), (w, h));
    }

    [Fact]
    public void Decode_returns_rgba_for_1200x630()
    {
        var (w, h, px) = GoldenImage.Decode(Golden("card-emoji"));
        Assert.Equal((1200, 630, 1200 * 630 * 4), (w, h, px.Length));
    }
}
