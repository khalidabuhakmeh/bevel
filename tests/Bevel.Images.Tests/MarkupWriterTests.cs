using System.Diagnostics;
using Bevel.Images.Internal;

namespace Bevel.Images.Tests;

public sealed class MarkupWriterTests
{
    private static BevelPreparedImage Optimized() => new("/img/a.jpg", 640, 480, "/img/a.480w.abc.webp 480w, /img/a.640w.def.webp 640w", "100vw", "image/webp", null);

    private static BevelPreparedImage Plain() => new("/img/a.png", null, null, null, "100vw", null, null);

    [Fact]
    public void Optimized_image_is_a_picture_with_the_BevelImage_attribute_order()
    {
        var html = ImageMarkupWriter.Write(Optimized(), "A <b>pic</b>", cssClass: "hero", fetchPriority: "high", loading: "eager");
        Assert.Equal(
            "<picture><source type=\"image/webp\" srcset=\"/img/a.480w.abc.webp 480w, /img/a.640w.def.webp 640w\" sizes=\"100vw\" />" +
            "<img src=\"/img/a.jpg\" width=\"640\" height=\"480\" alt=\"A &lt;b&gt;pic&lt;/b&gt;\" loading=\"eager\" decoding=\"async\" fetchpriority=\"high\" class=\"hero\" /></picture>",
            html);
    }

    [Fact]
    public void Plain_image_without_dimensions_omits_them()
    {
        Assert.Equal("<img src=\"/img/a.png\" alt=\"\" loading=\"lazy\" decoding=\"async\" />", ImageMarkupWriter.Write(Plain(), ""));
    }

    [Fact]
    public void Null_alt_is_omitted_and_values_are_encoded()
    {
        var html = ImageMarkupWriter.Write(Plain() with { Src = "/a\"b'c&.png" }, null);
        Assert.DoesNotContain(" alt=", html);
        Assert.Contains("src=\"/a&quot;b&#x27;c&amp;.png\"", html);
    }

    [Fact]
    public void Extra_attributes_follow_override_in_place_and_never_replace_src_srcset_or_sizes()
    {
        var html = ImageMarkupWriter.Write(Optimized(), "x", new Dictionary<string, object?>
        {
            ["data-x"] = "1\"2", ["Loading"] = "eager", ["src"] = "/evil.png", ["srcset"] = "/evil.png 1w", ["sizes"] = "1px",
            ["hidden"] = true, ["inert"] = false, ["width"] = 100,
        });
        Assert.Contains("srcset=\"/img/a.480w.abc.webp 480w", html);
        Assert.DoesNotContain("evil", html);
        Assert.DoesNotContain("1px", html);
        Assert.Contains("width=\"100\" height=\"480\" alt=\"x\" loading=\"eager\" decoding=\"async\" data-x=\"1&quot;2\" hidden />", html);
        Assert.DoesNotContain("inert", html);
    }

    [Fact]
    public void A_dark_pair_is_written_in_the_requested_structure_and_never_dropped()
    {
        var media = ImageMarkupWriter.Write(Optimized() with { Dark = Plain() }, "x");
        Assert.Equal(
            "<picture><source media=\"(prefers-color-scheme: dark)\" srcset=\"/img/a.png\" />" +
            "<source type=\"image/webp\" srcset=\"/img/a.480w.abc.webp 480w, /img/a.640w.def.webp 640w\" sizes=\"100vw\" />" +
            "<img src=\"/img/a.jpg\" width=\"640\" height=\"480\" alt=\"x\" loading=\"lazy\" decoding=\"async\" /></picture>", media);
        var attr = ImageMarkupWriter.Write(Optimized() with { Dark = Plain() }, "x", themeMode: BevelImageTheme.Attribute);
        Assert.Contains("<picture data-bevel-theme=\"light\"><source", attr);
        Assert.EndsWith("<picture data-bevel-theme=\"dark\"><img src=\"/img/a.png\" alt=\"x\" loading=\"lazy\" decoding=\"async\" /></picture>", attr);
    }

    [Fact]
    public void Marker_img_encodes_everything_and_keeps_a_stable_order()
    {
        var html = BevelImageMarkers.Img("/img/a b.png", "He said \"hi\" <3", darkSrc: "/img/a-dark.png", sizes: "(min-width: 64rem) 22rem, 100vw",
            attributes: new Dictionary<string, string> { ["class"] = "x\"y", ["data-bevel-theme"] = "attribute" });
        Assert.Equal(
            "<img data-bevel-image src=\"/img/a b.png\" alt=\"He said &quot;hi&quot; &lt;3\" data-bevel-dark=\"/img/a-dark.png\" " +
            "data-bevel-sizes=\"(min-width: 64rem) 22rem, 100vw\" class=\"x&quot;y\" data-bevel-theme=\"attribute\" />",
            html);
    }

    [Fact]
    public void Marker_img_ignores_reserved_attributes_and_rejects_bad_names()
    {
        var html = BevelImageMarkers.Img("/a.png", "", attributes: new Dictionary<string, string> { ["SRC"] = "/evil", ["srcset"] = "x", ["sizes"] = "y", ["data-bevel-dark"] = "/z" });
        Assert.Equal("<img data-bevel-image src=\"/a.png\" alt=\"\" />", html);
        Assert.Throws<ArgumentException>(() => BevelImageMarkers.Img("/a.png", "", attributes: new Dictionary<string, string> { ["onload=\"x\" a"] = "1" }));
        Assert.Throws<ArgumentNullException>(() => BevelImageMarkers.Img(null!, ""));
    }

    [Theory]
    [InlineData("x=\"\" onerror=\"alert(1)\" data-x")]
    [InlineData("a b")]
    [InlineData("a>b")]
    [InlineData("a/b")]
    [InlineData("a=b")]
    [InlineData("a\"b")]
    [InlineData("a\tb")]
    [InlineData("a\u0001b")]
    [InlineData("")]
    public void Writer_rejects_attribute_names_that_could_inject(string name)
    {
        Assert.Throws<ArgumentException>(() => ImageMarkupWriter.Write(Plain(), "", [new KeyValuePair<string, object?>(name, "1")]));
    }

    [Fact]
    public void Writer_accepts_ordinary_attribute_names()
    {
        var html = ImageMarkupWriter.Write(Plain(), "", [new("data-x", "1"), new("aria-label", "l"), new("@click", "f"), new("hidden", true)]);
        Assert.Contains(" data-x=\"1\" aria-label=\"l\" @click=\"f\" hidden />", html);
    }

    [Fact]
    public void Many_attributes_are_written_in_order_in_linear_time()
    {
        var image = new BevelPreparedImage("/a.png", null, null, null, "100vw", null, null);
        var attrs = new List<KeyValuePair<string, object?>>();
        for (var i = 0; i < 5000; i++) attrs.Add(new($"data-a{i}", i));
        attrs.Add(new("DATA-A0", "replaced")); // same name (case-insensitive) replaces in place
        attrs.Add(new("data-a1", false)); // removes
        var sw = Stopwatch.StartNew();
        var html = ImageMarkupWriter.Write(image, "", attrs);
        sw.Stop();
        Assert.True(sw.ElapsedMilliseconds < 2000, $"took {sw.ElapsedMilliseconds}ms");
        Assert.StartsWith("<img src=\"/a.png\" alt=\"\" loading=\"lazy\" decoding=\"async\" data-a0=\"replaced\" data-a2=\"2\"", html);
        Assert.DoesNotContain("data-a1=", html);
        Assert.EndsWith("data-a4999=\"4999\" />", html);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(html, "data-a2="));
    }
}
