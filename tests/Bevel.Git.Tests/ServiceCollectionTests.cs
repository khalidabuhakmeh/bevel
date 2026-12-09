using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Bevel.Git.Tests;

public sealed class ServiceCollectionTests
{
    [Fact]
    public void AddBevelGit_IsIdempotent_AndAppliesEveryConfigure()
    {
        var s = new ServiceCollection();
        s.AddSingleton(new BevelLoadContext(Path.GetTempPath()));
        s.AddBevelGit(o => o.Timeout = TimeSpan.FromSeconds(5));
        s.AddBevelGit(o => o.ExcludeBots = false);
        Assert.Single(s, d => d.ServiceType == typeof(IGitHistory));
        using var sp = s.BuildServiceProvider();
        Assert.IsType<GitHistory>(sp.GetRequiredService<IGitHistory>());
        Assert.Same(sp.GetRequiredService<IGitHistory>(), sp.GetRequiredService<IGitHistory>());
        var o = sp.GetRequiredService<IOptions<BevelGitOptions>>().Value;
        Assert.Equal(TimeSpan.FromSeconds(5), o.Timeout);
        Assert.False(o.ExcludeBots);
    }

    [Fact]
    public void Defaults_AndValidation()
    {
        var o = new BevelGitOptions();
        Assert.True(o.Enabled);
        Assert.Equal(TimeSpan.FromSeconds(30), o.Timeout);
        Assert.Equal(GitPathScope.DatasetFolders, o.PathScope);
        Assert.Empty(o.Paths);
        Assert.Equal(16, o.MaxScopeRuns);
        Assert.True(o.WarnOnShallowClone);
        Assert.Equal(GitFallback.None, o.Fallback);
        Assert.Equal(128L * 1024 * 1024, o.MaxOutputBytes);
        Assert.True(o.ExcludeBots);
        Assert.True(o.IncludeCoAuthors);
        Assert.Null(o.MaxContributors);
        Assert.Equal("git", o.GitExecutable);
        Assert.Throws<ArgumentOutOfRangeException>(() => o.MaxContributors = 0);
        o.MaxContributors = 3;
        Assert.Equal(3, o.MaxContributors);
    }
}
