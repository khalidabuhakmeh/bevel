using Bevel.Prebuild.BuildInfo;
using Xunit;

namespace Bevel.Tests.BuildInfo;

public sealed class RepositoryUrlNormalizerTests
{
    [Theory]
    [InlineData("https://github.com/o/r.git", "https://github.com/o/r")]
    [InlineData("https://github.com/o/r/", "https://github.com/o/r")]
    [InlineData("https://github.com/o/r?x=1#frag", "https://github.com/o/r")]
    [InlineData("git@github.com:o/r.git", "https://github.com/o/r")]
    [InlineData("git@github.com:o/r", "https://github.com/o/r")]
    [InlineData("ssh://git@github.com/o/r.git", "https://github.com/o/r")]
    [InlineData("ssh://git@gitlab.example.com:2222/g/sub/r.git", "https://gitlab.example.com/g/sub/r")]
    [InlineData("https://dev.azure.com/org/proj/_git/repo", "https://dev.azure.com/org/proj/_git/repo")]
    [InlineData("  https://GitHub.com/o/r.git  ", "https://github.com/o/r")]
    public void Normalizes(string input, string expected) =>
        Assert.Equal(expected, RepositoryUrlNormalizer.Normalize(input));

    [Theory]
    [InlineData("https://user:secret@github.com/o/r.git")]
    [InlineData("https://ghp_TOKEN123@github.com/o/r")]
    [InlineData("ssh://user:secret@host.example/o/r.git")]
    public void StripsCredentials(string input)
    {
        var result = RepositoryUrlNormalizer.Normalize(input);
        Assert.NotNull(result);
        Assert.DoesNotContain("secret", result);
        Assert.DoesNotContain("TOKEN123", result);
        Assert.DoesNotContain("ss@", result);
        Assert.DoesNotContain("@", result);
    }

    [Fact]
    public void AmbiguousUserinfo_NeverLeaks()
    {
        // Unparseable (null) or stripped; never contains the password remnant.
        var r = RepositoryUrlNormalizer.Normalize("https://u:p@ss@github.com/o/r");
        if (r is not null) Assert.DoesNotContain("@", r);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("file:///srv/git/repo.git")]
    [InlineData("/srv/git/repo.git")]
    [InlineData("../repo")]
    [InlineData(@"C:\work\repo")]
    [InlineData("not a url")]
    [InlineData("https://")]
    [InlineData("https://github.com/")]
    public void RejectsNonRemote(string? input) => Assert.Null(RepositoryUrlNormalizer.Normalize(input));

    [Theory]
    [InlineData("https://github.com/o/r", "https://github.com/o/r/commit/abc")]
    [InlineData("https://gitlab.com/o/r", "https://gitlab.com/o/r/-/commit/abc")]
    [InlineData("https://dev.azure.com/o/p/_git/r", "https://dev.azure.com/o/p/_git/r/commit/abc")]
    [InlineData("https://example.com/o/r", null)]
    public void CommitUrl(string repo, string? expected) =>
        Assert.Equal(expected, RepositoryUrlNormalizer.CommitUrl(repo, "abc"));

    [Fact]
    public void CommitUrl_NullInputs()
    {
        Assert.Null(RepositoryUrlNormalizer.CommitUrl(null, "abc"));
        Assert.Null(RepositoryUrlNormalizer.CommitUrl("https://github.com/o/r", null));
    }

    [Fact]
    public void SanitizeHttpUrl_DropsUserinfoAndFragment()
    {
        Assert.Equal("https://ci.example.com/run?id=1",
            RepositoryUrlNormalizer.SanitizeHttpUrl("https://u:secret@ci.example.com/run?id=1#x"));
        Assert.Null(RepositoryUrlNormalizer.SanitizeHttpUrl("javascript:alert(1)"));
        Assert.Null(RepositoryUrlNormalizer.SanitizeHttpUrl("ftp://x/y"));
    }
}
