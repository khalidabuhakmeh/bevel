using Bevel.StructuredData;
using Bevel.StructuredData.Internal;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bevel.StructuredData.Tests;

public class StructuredDataSetupTests
{
    private static ValidateOptionsResult Validate(Action<BevelStructuredDataOptions> c)
    {
        var o = new BevelStructuredDataOptions();
        c(o);
        return new BevelStructuredDataOptionsValidator().Validate(null, o);
    }

    [Fact]
    public void Defaults_are_valid()
    {
        var o = new BevelStructuredDataOptions();
        Assert.True(o.IncludeSiteNodesOnEveryPage);
        Assert.True(o.ValidateExport);
        Assert.True(Validate(_ => { }).Succeeded);
    }

    [Theory]
    [InlineData("https://example.com")]
    [InlineData("http://example.com/a?b=c")]
    [InlineData("/")]
    [InlineData("/logo.png")]
    public void Valid_urls_pass(string url) => Assert.True(Validate(o => o.OrganizationLogo = url).Succeeded);

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("JaVaScRiPt:alert(1)")]
    [InlineData("data:text/html,x")]
    [InlineData("//evil.com/x")]
    [InlineData("/a\\b")]
    [InlineData("https://exa\u0000mple.com")]
    [InlineData("https://example.com/\n")]
    [InlineData("ftp://example.com")]
    [InlineData("relative/path")]
    [InlineData("")]
    public void Unsafe_urls_fail_with_BEVEL119(string url)
    {
        var r = Validate(o => o.OrganizationUrl = url);
        Assert.True(r.Failed);
        Assert.Contains("BEVEL119", r.FailureMessage);
    }

    [Fact]
    public void Every_configured_url_is_checked()
    {
        Assert.True(Validate(o => o.SiteUrl = "javascript:x").Failed);
        Assert.True(Validate(o => o.OrganizationLogo = "data:x").Failed);
        Assert.True(Validate(o => o.OrganizationSameAs = ["https://ok.example", "javascript:x"]).Failed);
        Assert.True(Validate(o => o.OrganizationSameAs = ["https://ok.example", "/x"]).Succeeded);
    }

    [Theory]
    [InlineData("en", true)]
    [InlineData("en-US", true)]
    [InlineData("zh-Hant-TW", true)]
    [InlineData("e", false)]
    [InlineData("en_US", false)]
    [InlineData("en US", false)]
    [InlineData("<script>", false)]
    [InlineData("", false)]
    public void Language_must_look_like_BCP47(string tag, bool ok) => Assert.Equal(ok, Validate(o => o.Language = tag).Succeeded);

    [Fact]
    public void Double_registration_registers_once_and_applies_both_configures()
    {
        var s = new ServiceCollection();
        s.AddBevelStructuredData(o => o.SiteName = "A").AddBevelStructuredData(o => o.OrganizationName = "B");
        Assert.Single(s, d => d.ServiceType == typeof(IValidateOptions<BevelStructuredDataOptions>));
        Assert.Single(s, d => d.ServiceType == typeof(ISiteUrlGuard));
        Assert.Single(s, d => d.ServiceType == typeof(IExportModeDetector));
        s.AddLogging();
        using var sp = s.BuildServiceProvider();
        var o = sp.GetRequiredService<IOptions<BevelStructuredDataOptions>>().Value;
        Assert.Equal("A", o.SiteName);
        Assert.Equal("B", o.OrganizationName);
    }

    [Fact]
    public void Invalid_options_fail_on_resolve()
    {
        var s = new ServiceCollection();
        s.AddBevelStructuredData(o => o.SiteUrl = "javascript:x");
        using var sp = s.BuildServiceProvider();
        var ex = Assert.Throws<OptionsValidationException>(() => sp.GetRequiredService<IOptions<BevelStructuredDataOptions>>().Value);
        Assert.Contains("BEVEL119", ex.Message);
    }

    private sealed class Export(bool on) : IExportModeDetector { public bool IsExportMode => on; }

    private sealed class Capture : ILogger<SiteUrlGuard>
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Entries.Add((logLevel, formatter(state, exception)));
    }

    private static SiteUrlGuard Guard(string? siteUrl, bool export, Capture log) =>
        new(Options.Create(new BevelOptions { SiteUrl = siteUrl }), new Export(export), log);

    [Fact]
    public void Guard_throws_BEVEL118_in_export_mode()
    {
        var g = Guard(null, true, new Capture());
        var ex = Assert.Throws<BevelStructuredDataException>(() => g.CanEmit);
        Assert.Equal("BEVEL118", ex.Code);
        Assert.Contains("BEVEL118", ex.Message);
    }

    [Fact]
    public void Guard_logs_once_and_returns_false_in_dev()
    {
        var log = new Capture();
        var g = Guard(null, false, log);
        Assert.False(g.CanEmit);
        Assert.False(g.CanEmit);
        var e = Assert.Single(log.Entries);
        Assert.Equal(LogLevel.Warning, e.Level);
        Assert.Contains("BEVEL118", e.Message);
    }

    [Fact]
    public void Guard_returns_true_when_SiteUrl_set()
    {
        var log = new Capture();
        Assert.True(Guard("https://example.com", true, log).CanEmit);
        Assert.True(Guard("https://example.com", false, log).CanEmit);
        Assert.Empty(log.Entries);
    }
}
