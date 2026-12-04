using Bevel.Pagefind.Internal;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bevel.Pagefind.Tests;

public sealed class PagefindOptionsTests
{
    private static List<string> Errors(Action<BevelPagefindOptions> set)
    {
        var o = new BevelPagefindOptions();
        set(o);
        return PagefindOptionsValidator.Errors(o);
    }

    [Fact]
    public void Defaults_are_valid() => Assert.Empty(Errors(_ => { }));

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("/abs")]
    [InlineData("a/../b")]
    [InlineData("..")]
    [InlineData("a|b")]
    public void Bad_output_subdirectory_is_rejected(string value) => Assert.NotEmpty(Errors(o => o.OutputSubdirectory = value));

    [Fact]
    public void Blank_selector_is_rejected() => Assert.NotEmpty(Errors(o => o.ExcludeSelectors.Add(" ")));

    [Theory]
    [InlineData("--site")]
    [InlineData("--output-subdir")]
    [InlineData("--output-path")]
    [InlineData("--root-selector")]
    [InlineData("--exclude-selectors")]
    [InlineData("--glob")]
    [InlineData("--force-language")]
    [InlineData("--force-language=en")]
    public void Managed_flags_in_additional_arguments_are_rejected(string arg) =>
        Assert.NotEmpty(Errors(o => o.AdditionalArguments.Add(arg)));

    [Fact]
    public void Unmanaged_additional_argument_is_allowed() => Assert.Empty(Errors(o => o.AdditionalArguments.Add("--verbose")));

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void Non_positive_timeout_is_rejected(int seconds) => Assert.NotEmpty(Errors(o => o.Timeout = TimeSpan.FromSeconds(seconds)));

    [Theory]
    [InlineData("1.6.0", true)]
    [InlineData("1.7.0-beta.1", true)]
    [InlineData("1.6", false)]
    [InlineData("v1.6.0", false)]
    [InlineData("1.6.0/../x", false)]
    public void Version_is_validated(string v, bool ok) => Assert.Equal(ok, Errors(o => o.Version = v).Count == 0);

    [Fact]
    public void Sha256_must_be_64_hex()
    {
        Assert.Empty(Errors(o => o.Sha256 = new string('a', 64)));
        Assert.NotEmpty(Errors(o => o.Sha256 = new string('a', 63)));
        Assert.NotEmpty(Errors(o => o.Sha256 = new string('g', 64)));
    }

    [Fact]
    public void Failures_carry_BEVEL117_and_fail_options_resolution()
    {
        var services = new ServiceCollection().AddOptions().AddBevelPagefind(o => o.Timeout = TimeSpan.Zero);
        using var sp = services.BuildServiceProvider();
        var ex = Assert.Throws<OptionsValidationException>(() => sp.GetRequiredService<IOptions<BevelPagefindOptions>>().Value);
        Assert.Contains("BEVEL117", ex.Message);
    }

    [Fact]
    public void Calling_AddBevelPagefind_twice_registers_once_and_applies_both_configures()
    {
        var services = new ServiceCollection().AddOptions().AddLogging()
            .AddBevelPagefind(o => o.ForceLanguage = "en")
            .AddBevelPagefind(o => o.Glob = "**/*.html");
        Assert.Single(services, d => d.ServiceType == typeof(IBevelExportStep) && d.ImplementationType == typeof(PagefindExportStep));
        Assert.Single(services, d => d.ServiceType == typeof(IValidateOptions<BevelPagefindOptions>));
        using var sp = services.BuildServiceProvider();
        var o = sp.GetRequiredService<IOptions<BevelPagefindOptions>>().Value;
        Assert.Equal("en", o.ForceLanguage);
        Assert.Equal("**/*.html", o.Glob);
    }

    [Theory]
    [InlineData("../x")] [InlineData("a/../b")] [InlineData("a\\..\\b")] [InlineData("/abs")] [InlineData("")] [InlineData(" ")]
    public void Bad_dev_index_directory_is_rejected(string dir) => Assert.NotEmpty(Errors(o => o.DevIndexDirectory = dir));

    [Theory]
    [InlineData("obj/bevel/pagefind")] [InlineData("dev-index")] [InlineData("a/b.c/d")]
    public void Good_dev_index_directory_is_allowed(string dir) => Assert.Empty(Errors(o => o.DevIndexDirectory = dir));

    [Fact]
    public void Null_collections_are_rejected()
    {
        Assert.NotEmpty(Errors(o => o.ExcludeSelectors = null!));
        Assert.NotEmpty(Errors(o => o.AdditionalArguments = null!));
    }

    [Theory]
    [InlineData("verbose")] [InlineData("-v")]
    public void Additional_arguments_must_be_long_flags(string arg) => Assert.NotEmpty(Errors(o => o.AdditionalArguments.Add(arg)));

    [Fact]
    public void Multiple_problems_are_all_reported_with_BEVEL117()
    {
        var o = new BevelPagefindOptions { OutputSubdirectory = "..", Timeout = TimeSpan.Zero, DevIndexDirectory = "/abs", Version = "x", Sha256 = "z" };
        var r = new PagefindOptionsValidator().Validate(null, o);
        Assert.True(r.Failed);
        Assert.True(r.Failures!.Count() >= 5);
        Assert.All(r.Failures!, f => Assert.Contains("BEVEL117", f));
    }
}
