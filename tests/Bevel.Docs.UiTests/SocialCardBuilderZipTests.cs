using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace Bevel.Docs.UiTests;

/// <summary>"Download all (.zip)": the browser-built zip unzips with System.IO.Compression and is self-consistent.</summary>
public sealed class SocialCardBuilderZipTests(DocsSiteFixture site) : UiTest(site)
{
    private const string Root = "social-card/";

    private static uint Crc32(byte[] data)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var b in data)
        {
            crc ^= b;
            for (var k = 0; k < 8; k++) crc = (crc & 1) != 0 ? 0xEDB88320u ^ (crc >> 1) : crc >> 1;
        }
        return ~crc;
    }

    private static Dictionary<string, byte[]> Unzip(byte[] zip)
    {
        using var archive = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read);
        var map = new Dictionary<string, byte[]>();
        foreach (var e in archive.Entries)
        {
            using var s = e.Open();
            using var ms = new MemoryStream();
            s.CopyTo(ms);
            Assert.Equal(e.Length, ms.Length);
            Assert.Equal(e.Crc32, Crc32(ms.ToArray()));
            map[e.FullName] = ms.ToArray();
        }
        return map;
    }

    private static string Text(Dictionary<string, byte[]> zip, string path) => Encoding.UTF8.GetString(zip[Root + path]);

    private async Task<(BuilderPage Builder, string FileName, byte[] Bytes, Dictionary<string, byte[]> Zip)> ExportAsync(object? settings, Func<BuilderPage, Task>? before = null)
    {
        var builder = new BuilderPage(Page, Site.BuilderUrl);
        await builder.GotoAsync(settings is null ? "" : BuilderPage.EncodeHash(settings));
        if (before is not null) await before(builder);
        var (name, bytes) = await builder.DownloadZipAsync();
        return (builder, name, bytes, Unzip(bytes));
    }

    private void AssertSelfConsistent(BuilderPage b, Dictionary<string, byte[]> zip, string razorTab, string razorFile)
    {
        var css = Text(zip, "wwwroot/cards/social-card.css");
        var program = Text(zip, "README.md");
        // Every path referenced by emitted code exists in the zip.
        foreach (Match m in Regex.Matches(css, "url\\(\"/_card/assets/([^\"]+)\"\\)"))
            Assert.Contains(Root + "wwwroot/" + m.Groups[1].Value, zip.Keys);
        foreach (Match m in Regex.Matches(program, "\"wwwroot/([^\"]+)\""))
            Assert.Contains(Root + "wwwroot/" + m.Groups[1].Value, zip.Keys);
        foreach (Match m in Regex.Matches(program, "o\\.Background = \"([^\"]+)\""))
            Assert.Contains(Root + "wwwroot/" + m.Groups[1].Value, zip.Keys);
        Assert.Contains(Root + "Components/" + razorFile, zip.Keys);
        foreach (var (path, data) in zip)
            if (path.EndsWith(".md") || path.EndsWith(".css") || path.EndsWith(".razor"))
                if (!path.Contains("licenses/")) Assert.DoesNotContain("sketch", Encoding.UTF8.GetString(data), StringComparison.OrdinalIgnoreCase);
    }

    private async Task AssertTextEntriesAsync(BuilderPage b, Dictionary<string, byte[]> zip, string razorFile, string shareHashContains = "#v=1&s=")
    {
        Assert.Equal(await b.OutputTextAsync("razor"), Text(zip, "Components/" + razorFile));
        Assert.Equal(await b.OutputTextAsync("css"), Text(zip, "wwwroot/cards/social-card.css"));
        var readme = Text(zip, "README.md");
        foreach (var key in new[] { "program", "mapping", "meta", "yaml" })
            Assert.Contains((await b.OutputTextAsync(key)).TrimEnd(), readme);
        Assert.Contains(await b.Page.EvaluateAsync<string>("() => location.origin + location.pathname + location.hash"), readme);
        Assert.Contains(shareHashContains, readme);
        Assert.Contains("```csharp", readme);
    }

    private void AssertServedBytes(Dictionary<string, byte[]> zip, string zipPath, string sitePath) =>
        Assert.Equal(File.ReadAllBytes(Path.Combine(Site.SiteDirectory, sitePath)), zip[Root + zipPath]);

    [Fact]
    public async Task Default_zip_has_template_css_and_readme_only()
    {
        var (b, name, _, zip) = await ExportAsync(null);
        Assert.Equal("social-card.zip", name);
        Assert.Equal(new[] { Root + "Components/SocialCard.razor", Root + "README.md", Root + "wwwroot/cards/social-card.css" }.Order(), zip.Keys.Order());
        await AssertTextEntriesAsync(b, zip, "SocialCard.razor");
        AssertSelfConsistent(b, zip, "razor", "SocialCard.razor");
        Assert.Equal("Downloaded social-card.zip", await b.Status.TextContentAsync());
    }

    [Fact]
    public async Task Image_style_zip_relies_on_the_package_background()
    {
        var (b, _, _, zip) = await ExportAsync(new { style = "bevel" });
        Assert.Equal(3, zip.Count);
        Assert.Contains("built into Bevel.SocialCards", Text(zip, "README.md"));
        await AssertTextEntriesAsync(b, zip, "SocialCard.razor");
        AssertSelfConsistent(b, zip, "razor", "SocialCard.razor");
    }

    [Fact]
    public async Task Arabic_preset_zip_has_font_file_and_ofl_license()
    {
        var (b, _, _, zip) = await ExportAsync(new { font = "noto-sans-arabic", data = new { dir = "rtl" } });
        const string font = "wwwroot/fonts/social-card-examples/NotoSansArabic-subset.woff2";
        Assert.Contains(Root + font, zip.Keys);
        AssertServedBytes(zip, font, "fonts/social-card-examples/NotoSansArabic-subset.woff2");
        AssertServedBytes(zip, "licenses/OFL-NotoSansArabic.txt", "fonts/social-card-examples/OFL-NotoSansArabic.txt");
        Assert.Contains(font, Text(zip, "README.md"));
        await AssertTextEntriesAsync(b, zip, "SocialCard.razor");
        AssertSelfConsistent(b, zip, "razor", "SocialCard.razor");
    }

    [Fact]
    public async Task Emoji_preset_zip_has_twemoji_font_license_and_attribution()
    {
        var (b, _, _, zip) = await ExportAsync(new { font = "twemoji" });
        AssertServedBytes(zip, "wwwroot/fonts/social-card-examples/TwemojiMozilla-subset.woff2", "fonts/social-card-examples/TwemojiMozilla-subset.woff2");
        AssertServedBytes(zip, "licenses/TwemojiMozilla-LICENSE.md", "fonts/social-card-examples/TwemojiMozilla-LICENSE.md");
        Assert.Contains("CC-BY 4.0", Text(zip, "README.md"));
        AssertSelfConsistent(b, zip, "razor", "SocialCard.razor");
    }

    [Fact]
    public async Task Uploaded_background_is_in_the_zip_byte_for_byte()
    {
        var png = await File.ReadAllBytesAsync(Path.Combine(Site.SiteDirectory, "social-card-builder", "styles", "mesh", "background.png"), TestContext.Current.CancellationToken);
        var (b, _, _, zip) = await ExportAsync(null, async bp =>
        {
            await bp.Page.Locator("input[type=file]").SetInputFilesAsync(new FilePayload { Name = "my bg.png", MimeType = "image/png", Buffer = png });
            await Expect(bp.Output("program")).ToContainTextAsync("o.Background = \"cards/my bg.png\"");
        });
        Assert.Equal(png, zip[Root + "wwwroot/cards/my bg.png"]);
        AssertSelfConsistent(b, zip, "razor", "SocialCard.razor");
        Assert.Contains("not part of the link", Text(zip, "README.md"));
    }

    [Fact]
    public async Task Named_template_collection_zip_is_named_after_the_template()
    {
        var (b, name, _, zip) = await ExportAsync(new { style = "gradient", template = "launch", mapping = "collection" });
        Assert.Equal("launch-social-card.zip", name);
        await AssertTextEntriesAsync(b, zip, "LaunchCard.razor");
        AssertSelfConsistent(b, zip, "razor", "LaunchCard.razor");
        Assert.Contains("MapSocialCards<Post>", Text(zip, "README.md"));
    }

    [Fact]
    public async Task Custom_font_zip_says_the_file_is_missing()
    {
        var (_, _, _, zip) = await ExportAsync(new { font = "custom", customFont = new { family = "Noto Sans Thai", file = "NotoSansThai.woff2" } });
        Assert.DoesNotContain(zip.Keys, k => k.EndsWith(".woff2"));
        Assert.Contains("only knows its name", Text(zip, "README.md"));
    }

    [Fact]
    public async Task Same_settings_give_identical_bytes_and_stay_same_origin()
    {
        var external = new List<string>();
        Page.Request += (_, r) =>
        {
            if (!r.Url.StartsWith(Site.BaseUrl, StringComparison.Ordinal) && !r.Url.StartsWith("https://www.googletagmanager.com/", StringComparison.Ordinal) && !r.Url.StartsWith("blob:") && !r.Url.StartsWith("data:") && !r.Url.StartsWith("about:")) external.Add(r.Url);
        };
        var settings = new { font = "noto-sans-jp", style = "mesh" };
        var (_, _, first, z1) = await ExportAsync(settings);
        var (_, _, second, z2) = await ExportAsync(settings);
        foreach (var k in z1.Keys) Assert.True(z1[k].AsSpan().SequenceEqual(z2[k]), "differs: " + k);
        Assert.Equal(first, second);
        Assert.Empty(external);
    }

    [Fact]
    public async Task Zip_button_has_accessible_name_announces_status_and_passes_axe()
    {
        var b = new BuilderPage(Page, Site.BuilderUrl);
        await b.GotoAsync();
        await Expect(b.ZipButton).ToHaveTextAsync("Download all (.zip)");
        await b.DownloadZipAsync();
        await Expect(b.Status).ToHaveTextAsync("Downloaded social-card.zip");
        Assert.Equal("polite", await b.Status.GetAttributeAsync("aria-live"));
        await AssertNoSeriousA11yViolationsAsync();
    }

    [Fact]
    public async Task A_failed_fetch_reports_an_error_in_the_status()
    {
        var b = new BuilderPage(Page, Site.BuilderUrl);
        await b.GotoAsync(BuilderPage.EncodeHash(new { font = "twemoji" }));
        await Page.RouteAsync("**/*.woff2", r => r.FulfillAsync(new() { Status = 404 }));
        await b.ZipButton.ClickAsync();
        await Expect(b.Status).ToContainTextAsync("Could not create the zip");
    }

    [Fact]
    public async Task Every_non_bundled_font_preset_exports_its_license_with_the_font_file()
    {
        var b = new BuilderPage(Page, Site.BuilderUrl);
        await b.GotoAsync();
        var ids = await Page.EvaluateAsync<string[]>("() => window.socialCardBuilder.bundle.fonts.filter(f => !f.bundled).map(f => f.id)");
        Assert.NotEmpty(ids);
        foreach (var id in ids)
        {
            var (_, _, _, zip) = await ExportAsync(new { font = id });
            var fonts = zip.Keys.Where(k => k.Contains("/wwwroot/fonts/") && k.EndsWith(".woff2")).ToList();
            var licenses = zip.Keys.Where(k => k.StartsWith(Root + "licenses/", StringComparison.Ordinal)).ToList();
            Assert.True(fonts.Count >= 1, $"{id}: no font file");
            Assert.True(licenses.Count >= 1, $"{id}: no license file");
            foreach (var l in licenses) Assert.NotEmpty(zip[l]);
        }
    }

    [Fact]
    public async Task Jetbrains_license_is_the_served_ofl_text()
    {
        var (_, _, _, zip) = await ExportAsync(new { font = "jetbrains-mono" });
        AssertServedBytes(zip, "licenses/JetBrainsMono-OFL.txt", "fonts/JetBrainsMono-OFL.txt");
        Assert.Contains("SIL OPEN FONT LICENSE Version 1.1", Text(zip, "licenses/JetBrainsMono-OFL.txt"));
    }
}
