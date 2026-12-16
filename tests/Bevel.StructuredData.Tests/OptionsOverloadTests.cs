using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace Bevel.StructuredData.Tests;

public sealed class OptionsOverloadTests
{
    private sealed class Dep
    {
        public string Name => "From DI";
    }

    [Fact]
    public void DiAwareOverload_ResolvesServices_AndOldLambdaStillCompiles()
    {
        var services = new ServiceCollection().AddLogging();
        services.AddSingleton<Dep>();
        services.AddBevelStructuredData((o, sp) => o.SiteName = sp.GetRequiredService<Dep>().Name);
        services.AddBevelStructuredData(o => o.OrganizationName = "Org");
        using var sp = services.BuildServiceProvider();
        var options = sp.GetRequiredService<IOptions<BevelStructuredDataOptions>>().Value;
        Assert.Equal("From DI", options.SiteName);
        Assert.Equal("Org", options.OrganizationName);
    }

    [Fact]
    public void NullConfigure_IsNotAmbiguous() =>
        Assert.NotNull(new ServiceCollection().AddBevelStructuredData(null));
}
