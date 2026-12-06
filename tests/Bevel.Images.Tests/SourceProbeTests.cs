using Bevel.Images.Internal;
using Microsoft.Extensions.DependencyInjection;

namespace Bevel.Images.Tests;

/// <summary>Over-limit raster sources and the SVG size window.</summary>
public sealed class SourceProbeTests : ImagesScopeTestBase
{
    [Fact]
    public async Task An_over_limit_png_keeps_its_size_and_warns()
    {
        using var root = Build(configure: o => o.MaxSourcePixels = 10);
        using var scope = root.CreateScope();
        var r = await Prep(scope).PrepareAsync(new PrepareRequest("/pics/alpha.png"), Ct);
        Assert.Empty(r.Variants);
        Assert.Equal((640, 480), (r.Width, r.Height));
        Assert.Contains(_log, static m => m.StartsWith("warning BEVEL132:", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(40, true)] // the root tag ends before the 64 KB window does
    [InlineData(10, false)] // the root tag starts just before the boundary and is cut off
    public void An_svg_root_tag_is_read_only_when_it_lies_within_the_first_64_KB(int tagStartsBefore, bool found)
    {
        const string tag = "<svg width=\"30\" height=\"20\"/>"; // 27 characters
        var path = Path.Combine(_root, "b.svg");
        File.WriteAllText(path, new string(' ', 64 * 1024 - tagStartsBefore) + tag);
        Assert.Equal(found ? (30, 20) : null, SvgDimensions.TryRead(path));
    }

    [Theory]
    [InlineData("<!-- <svg width=\"1\" height=\"1\"> --><svg width=\"30\" height=\"20\"/>", 30, 20)]
    [InlineData("<?xml version=\"1.0\"?><?pi <svg width=\"1\" height=\"1\">?><svg width=\"30\" height=\"20\"/>", 30, 20)]
    [InlineData("<!DOCTYPE svg [ <!ENTITY a \"<svg width='1' height='1'>\"> <!-- ] > --> ]><svg width=\"30\" height=\"20\"/>", 30, 20)]
    [InlineData("<!DOCTYPE svg PUBLIC \"-//W3C//DTD SVG 1.1//EN\" \"http://www.w3.org/Graphics/SVG/1.1/DTD/svg11.dtd\"><svg width=\"30\" height=\"20\"/>", 30, 20)]
    [InlineData("<![CDATA[ <svg width=\"1\" height=\"1\"> ]]><svg width=\"30\" height=\"20\"/>", 30, 20)]
    [InlineData("\uFEFF  <svg:svg xmlns:svg=\"http://www.w3.org/2000/svg\" width=\"30\" height=\"20\"/>", 30, 20)]
    [InlineData("<svg viewBox=\"0 0 30 20\" data-x=\"a>b\"/>", 30, 20)]
    public void The_first_real_element_decides_the_svg_size(string svg, int w, int h) =>
        Assert.Equal((w, h), SvgDimensions.TryParse(svg));

    [Theory]
    [InlineData("<html><svg width=\"30\" height=\"20\"/></html>")]
    [InlineData("<!-- <svg width=\"30\" height=\"20\"/> -->")]
    [InlineData("<?xml <svg width=\"30\" height=\"20\"/>")]
    [InlineData("text <svg width=\"30\" height=\"20\"/>")]
    [InlineData("<SVG width=\"30\" height=\"20\"/>")]
    [InlineData("<svgx width=\"30\" height=\"20\"/>")]
    [InlineData("<g:svgx width=\"30\" height=\"20\"/>")]
    [InlineData("<![CDATA[ <svg width=\"30\" height=\"20\"/> ")]
    public void A_non_svg_first_element_or_unterminated_prolog_gives_no_size(string svg) =>
        Assert.Null(SvgDimensions.TryParse(svg));
}
