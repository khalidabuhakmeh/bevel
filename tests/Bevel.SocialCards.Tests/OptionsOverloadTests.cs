using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace Bevel.SocialCards.Tests;

public sealed class OptionsOverloadTests
{
    private sealed class Dep
    {
        public int Width => 1200;
    }

    [Fact]
    public void DiAwareOverload_ResolvesServices_AndOldLambdaStillCompiles()
    {
        var services = new ServiceCollection().AddLogging();
        services.AddSingleton<Dep>();
        services.AddBevelSocialCards((o, sp) => _ = sp.GetRequiredService<Dep>().Width + o.MaxParallelism);
        services.AddBevelSocialCards(o => o.MaxParallelism = 2);
        using var sp = services.BuildServiceProvider();
        Assert.Equal(2, sp.GetRequiredService<IOptions<BevelSocialCardOptions>>().Value.MaxParallelism);
    }

    [Fact]
    public void DiAwareOverload_AppliesCallback()
    {
        var services = new ServiceCollection().AddLogging();
        services.AddSingleton<Dep>();
        services.AddBevelSocialCards((o, sp) => o.MaxParallelism = sp.GetRequiredService<Dep>().Width);
        using var sp = services.BuildServiceProvider();
        Assert.Equal(1200, sp.GetRequiredService<IOptions<BevelSocialCardOptions>>().Value.MaxParallelism);
    }

    [Fact]
    public void NullConfigure_IsNotAmbiguous() =>
        Assert.NotNull(new ServiceCollection().AddBevelSocialCards(null));
}
