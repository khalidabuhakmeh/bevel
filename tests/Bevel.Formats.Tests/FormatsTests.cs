using Bevel.Csv;
using Bevel.Formats;
using Microsoft.Extensions.DependencyInjection;

namespace Bevel.Formats.Tests;

public sealed class FormatsTests
{
    private static string Describe(IServiceCollection services)
    {
        using var sp = services.BuildServiceProvider();
        return sp.GetRequiredService<BevelFormatRegistry>().Describe();
    }

    [Fact]
    public void AddBevelFormats_RegistersCsvTsvAndToml()
    {
        var services = new ServiceCollection();
        services.AddBevelFormats();
        var d = Describe(services);
        Assert.Contains(".csv", d);
        Assert.Contains(".tsv", d);
        Assert.Contains(".toml", d);
    }

    [Fact]
    public void AddBevelCsvBeforeAddBevelFormats_DoesNotConflict()
    {
        var services = new ServiceCollection();
        services.AddBevelCsv();
        services.AddBevelFormats(o => o.TrimFields = true);
        var d = Describe(services);
        Assert.Contains(".csv", d);
        Assert.Contains(".toml", d);
    }

    [Fact]
    public void CsvCallback_IsApplied()
    {
        var services = new ServiceCollection();
        services.AddBevelFormats(o => o.TrimFields = true);
        using var sp = services.BuildServiceProvider();
        Assert.True(sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<BevelCsvOptions>>().Value.TrimFields);
    }
}
