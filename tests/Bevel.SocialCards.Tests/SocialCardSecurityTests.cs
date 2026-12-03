using System.Text.RegularExpressions;
using Bevel.SocialCards.Internal;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;

namespace Bevel.SocialCards.Tests;

/// <summary>Card data is untrusted: paths stay inside the web root and can never break out of CSS or the style element.</summary>
public sealed class SocialCardSecurityTests : IDisposable
{
    private static readonly byte[] Secret = [0x89, 0x50, 0x4E, 0x47, 0xDE, 0xAD, 0xBE, 0xEF];

    private readonly string _root = Path.Combine(Path.GetTempPath(), "bevel-sc-sec-" + Guid.NewGuid().ToString("N"));
    private string Web => Path.Combine(_root, "wwwroot");

    public SocialCardSecurityTests()
    {
        Directory.CreateDirectory(Path.Combine(Web, "cards"));
        File.WriteAllBytes(Path.Combine(_root, "private.png"), Secret);
        File.WriteAllText(Path.Combine(_root, "appsettings.json"), "{\"secret\":true}");
        File.WriteAllBytes(Path.Combine(Web, "cards", "ok.png"), [1, 2, 3]);
        File.WriteAllText(Path.Combine(Web, "cards", "ok.css"), ".social-card{color:red}");
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    private static BevelSocialCardOptions Site(Action<BevelSocialCardOptions>? f = null)
    {
        var o = new BevelSocialCardOptions();
        f?.Invoke(o);
        return o;
    }

    private static SocialCardResolved Resolve(SocialCardData card, BevelSocialCardOptions? site = null) =>
        SocialCardResolver.Resolve("/cards/x.png", card, null, site ?? Site());

    private ISocialCardAssetSource Source() => new CompositeSocialCardAssetSource(
        new FileSocialCardAssetSource(new PhysicalFileProvider(Web), Web),
        new FileSocialCardAssetSource(new PhysicalFileProvider(Web), Web, FileSocialCardAssetSource.WebOnlyPrefix),
        new FileSocialCardAssetSource(new PhysicalFileProvider(_root), _root),
        EmbeddedSocialCardAssetSource.Instance);

    private async Task<string> Build(SocialCardResolved r) =>
        await SocialCardDocumentBuilder.BuildAsync(r.Card, r.Snapshot, [], Source(), new ServiceCollection().AddLogging().BuildServiceProvider());

    public static TheoryData<string> BadPaths() => new()
    {
        "../appsettings.json", "..%2fappsettings.json", "%2e%2e/appsettings.json", "..\\appsettings.json", "cards\\..\\..\\appsettings.json",
        "cards/../../appsettings.json", "/etc/passwd", "C:\\Windows\\win.ini", "C:/Windows/win.ini", "//server/share/x.png", "\\\\server\\share\\x.png",
        "file:///etc/passwd", "https://example.com/x.png", "http://127.0.0.1/x.png", "data:image/png;base64,AAAA", "cards/a\0b.png", "cards/a\nb.png",
        "\")}</style><img src=x>", "x);} body{background:red", "a.png\")", "a'b.png", "a(b).png", "a<b>.png", "a;b.png", "a{b}.png", "cards//a.png",
    };

    [Theory]
    [MemberData(nameof(BadPaths))]
    public void Card_background_with_an_unsafe_path_is_BEVEL110(string path)
    {
        var ex = Assert.Throws<BevelSocialCardException>(() => Resolve(new SocialCardData { Title = "T", Background = path }));
        Assert.Equal("BEVEL110", ex.Code);
        Assert.Contains("Background", ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("<", ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("</style", ex.Message, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(BadPaths))]
    public void Card_stylesheet_with_an_unsafe_path_is_BEVEL110(string path)
    {
        var ex = Assert.Throws<BevelSocialCardException>(() => Resolve(new SocialCardData { Title = "T", Stylesheets = [path] }));
        Assert.Equal("BEVEL110", ex.Code);
        Assert.Contains("Stylesheets", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Long_markup_values_are_truncated_in_the_message()
    {
        var ex = Assert.Throws<BevelSocialCardException>(() => Resolve(new SocialCardData { Title = "T", Background = "<img src=x onerror=alert(1)>" + new string('a', 500) }));
        Assert.DoesNotContain("<img", ex.Message, StringComparison.Ordinal);
        Assert.True(ex.Message.Length < 700);
    }

    [Fact]
    public void Valid_card_paths_are_accepted_and_marked_as_card_trust()
    {
        var r = Resolve(new SocialCardData { Title = "T", Background = "cards/ok.png", Stylesheets = ["cards/ok.css"] }, Site(o => o.Stylesheets.Add("site.css")));
        Assert.True(r.Snapshot.BackgroundFromCard);
        Assert.Equal(["site.css", "cards/ok.css"], r.Snapshot.Stylesheets);
        Assert.Equal([false, true], r.Snapshot.StylesheetsFromCard);
    }

    [Fact]
    public void Options_background_is_not_card_trust()
    {
        var r = Resolve(new SocialCardData { Title = "T" }, Site(o => o.Background = "private.png"));
        Assert.False(r.Snapshot.BackgroundFromCard);
    }

    [Fact]
    public async Task Card_background_naming_a_content_root_file_is_not_served()
    {
        // private.png exists only in the content root. The syntax is valid, but card data resolves in wwwroot only.
        var r = Resolve(new SocialCardData { Title = "T", Background = "private.png" });
        var html = await Build(r);
        Assert.Contains("/_card/web/private.png", html, StringComparison.Ordinal);
        Assert.Null(await Source().TryGetAsync("/_card/web/private.png", TestContext.Current.CancellationToken));

        var render = await new SocialCardHtmlEngine().RenderAsync(html, Source(), new SocialCardViewport(1200, 630), TestContext.Current.CancellationToken);
        Assert.DoesNotContain(render.ServedAssets, s => s.Sha256 is not null && s.Url.Contains("private", StringComparison.Ordinal));
        Assert.Contains(render.Misses, m => m.Contains("private.png", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Card_background_inside_wwwroot_is_served()
    {
        var html = await Build(Resolve(new SocialCardData { Title = "T", Background = "cards/ok.png" }));
        Assert.NotNull(await Source().TryGetAsync("/_card/web/cards/ok.png", TestContext.Current.CancellationToken));
        Assert.Contains("url(\"/_card/web/cards/ok.png\")", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Options_background_in_the_content_root_still_works()
    {
        var r = Resolve(new SocialCardData { Title = "T" }, Site(o => o.Background = "private.png"));
        var html = await Build(r);
        Assert.Contains("/_card/assets/private.png", html, StringComparison.Ordinal);
        var a = await Source().TryGetAsync("/_card/assets/private.png", TestContext.Current.CancellationToken);
        Assert.Equal(Secret, a!.Bytes);
    }

    [Theory]
    [InlineData("/_card/assets/../appsettings.json")]
    [InlineData("/_card/assets/..%2fappsettings.json")]
    [InlineData("/_card/assets/%2e%2e/appsettings.json")]
    [InlineData("/_card/assets/..%5cappsettings.json")]
    [InlineData("/_card/assets/%252e%252e/appsettings.json")]
    [InlineData("/_card/web/../appsettings.json")]
    [InlineData("/_card/web/..%2fprivate.png")]
    [InlineData("/_card/assets/cards%2f..%2f..%2fappsettings.json")]
    [InlineData("/_card/assets/C:/Windows/win.ini")]
    [InlineData("/_card/assets//etc/passwd")]
    public async Task Loader_side_rejects_traversal_and_encoded_variants(string url)
    {
        Assert.Null(await Source().TryGetAsync(url, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_symlink_in_wwwroot_pointing_outside_is_rejected()
    {
        var link = Path.Combine(Web, "cards", "leak.png");
        var dirLink = Path.Combine(Web, "leakdir");
        try
        {
            File.CreateSymbolicLink(link, Path.Combine(_root, "private.png"));
            Directory.CreateSymbolicLink(dirLink, _root);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or PlatformNotSupportedException)
        {
            return; // cannot create symlinks here
        }

        var ct = TestContext.Current.CancellationToken;
        Assert.Null(await Source().TryGetAsync("/_card/web/cards/leak.png", ct));
        Assert.Null(await Source().TryGetAsync("/_card/assets/cards/leak.png", ct)); // wwwroot link rejected; content root has no cards/leak.png
        Assert.Null(await Source().TryGetAsync("/_card/web/leakdir/private.png", ct));
    }

    [Theory]
    [InlineData("\")}</style><img src=x>")]
    [InlineData("x);} body{background:red")]
    [InlineData("a\"b")]
    public async Task Code_level_background_payloads_never_break_out_of_the_style_element(string payload)
    {
        // Code-level paths are not syntax restricted, so the output escaping has to hold on its own.
        string html;
        try
        {
            html = await Build(Resolve(new SocialCardData { Title = "T" }, Site(o => o.Background = payload)));
        }
        catch (BevelSocialCardException)
        {
            return; // rejected outright is also safe
        }

        AssertNoBreakout(html);
    }

    [Fact]
    public async Task Code_level_background_with_markup_characters_is_percent_encoded()
    {
        var html = await Build(Resolve(new SocialCardData { Title = "T" }, Site(o => o.Background = "cards/a\"b<c>(d);e.png")));
        AssertNoBreakout(html);
        Assert.Contains("a%22b%3Cc%3E%28d%29%3Be.png", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Code_level_prefixed_paths_are_encoded_and_checked_too()
    {
        var html = await Build(Resolve(new SocialCardData { Title = "T" }, Site(o => o.Background = "/_card/assets/a\"b.png")));
        AssertNoBreakout(html);
        Assert.Throws<BevelSocialCardException>(() => Resolve(new SocialCardData { Title = "T" }, Site(o => o.Background = "/_card/../x.png")) is { } r ? Build(r).GetAwaiter().GetResult() : "");
    }

    [Fact]
    public async Task A_stylesheet_file_containing_end_style_is_rejected_with_BEVEL110()
    {
        await File.WriteAllTextAsync(Path.Combine(Web, "cards", "evil.css"), ".a{color:red}</style><img src=x><style>", TestContext.Current.CancellationToken);
        var r = Resolve(new SocialCardData { Title = "T", Stylesheets = ["cards/evil.css"] });
        var ex = await Assert.ThrowsAsync<BevelSocialCardException>(() => Build(r));
        Assert.Equal("BEVEL110", ex.Code);

        await File.WriteAllTextAsync(Path.Combine(Web, "cards", "evil2.css"), ".a{}</STYLE ><img src=x>", TestContext.Current.CancellationToken);
        var ex2 = await Assert.ThrowsAsync<BevelSocialCardException>(() => Build(Resolve(new SocialCardData { Title = "T" }, Site(o => o.Stylesheets.Add("cards/evil2.css")))));
        Assert.Equal("BEVEL110", ex2.Code);
    }

    [Fact]
    public async Task A_clean_card_stylesheet_is_inlined_and_the_document_has_the_expected_elements()
    {
        var html = await Build(Resolve(new SocialCardData { Title = "T", Background = "cards/ok.png", Stylesheets = ["cards/ok.css"] }));
        AssertNoBreakout(html);
        Assert.Contains(".social-card{color:red}", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Css_string_escaper_never_emits_markup_or_quotes()
    {
        var s = SocialCardPathPolicy.CssString("a\"b\\c<d>e&f\ng(h);{i}'");
        Assert.DoesNotContain("<", s, StringComparison.Ordinal);
        Assert.DoesNotContain("\n", s, StringComparison.Ordinal);
        Assert.StartsWith("\"", s, StringComparison.Ordinal);
        Assert.EndsWith("\"", s, StringComparison.Ordinal);
        Assert.DoesNotContain('"', s[1..^1].Replace("\\22 ", "", StringComparison.Ordinal));
        Assert.Contains("\\3C ", s, StringComparison.Ordinal);
    }

    [Fact]
    public void Component_Asset_rejects_traversal_and_encodes_segments()
    {
        Assert.Equal("/_card/assets/cards/a%20b%22.svg", AssetProbe.Call("cards/a b\".svg"));
        Assert.Throws<ArgumentException>(() => AssetProbe.Call("../x.svg"));
        Assert.Throws<ArgumentException>(() => AssetProbe.Call("C:/x.svg"));
    }

    /// <summary>The document is: head with only known style elements, no foreign elements, and no raw end-style inside a style.</summary>
    private static void AssertNoBreakout(string html)
    {
        var head = html[..html.IndexOf("</head>", StringComparison.Ordinal)];
        Assert.DoesNotContain("<img", head, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<script", head, StringComparison.OrdinalIgnoreCase);
        // Every <style ...> is closed by exactly one </style> and nothing else sits between style elements except whitespace.
        var opens = Regex.Matches(head, "<style", RegexOptions.IgnoreCase).Count;
        var closes = Regex.Matches(head, "</style>", RegexOptions.IgnoreCase).Count;
        Assert.Equal(opens, closes);
        foreach (Match m in Regex.Matches(head, "<style[^>]*>(.*?)</style>", RegexOptions.Singleline | RegexOptions.IgnoreCase))
        {
            Assert.DoesNotContain("<", m.Groups[1].Value, StringComparison.Ordinal);
        }

        var outside = Regex.Replace(head, "<style[^>]*>.*?</style>", "", RegexOptions.Singleline | RegexOptions.IgnoreCase);
        Assert.Single(Regex.Matches(outside, "<meta"));
        Assert.DoesNotContain("body{background:red", outside, StringComparison.Ordinal);
        Assert.DoesNotContain("<img", html, StringComparison.OrdinalIgnoreCase);
    }

    private sealed class AssetProbe : SocialCardComponent
    {
        public static string Call(string p) => Asset(p);
    }
}
