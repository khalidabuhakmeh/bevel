using Bevel.Prebuild.BuildInfo;
using Xunit;

namespace Bevel.Tests.BuildInfo;

public sealed class GitOutputParserTests
{
    private const string Hash = "0123456789abcdef0123456789abcdef01234567";

    [Fact]
    public void ParseLog_Full()
    {
        var g = GitOutputParser.ParseLog($"{Hash}\0" + "2024-05-06T07:08:09+02:00\0Ada Lovelace\0Fix: the thing\n");
        Assert.NotNull(g);
        Assert.Equal(Hash, g.Hash);
        Assert.Equal(new DateTimeOffset(2024, 5, 6, 7, 8, 9, TimeSpan.FromHours(2)), g.CommitDate);
        Assert.Equal(TimeSpan.FromHours(2), g.CommitDate!.Value.Offset);
        Assert.Equal("Ada Lovelace", g.AuthorName);
        Assert.Equal("Fix: the thing", g.Subject);
    }

    [Fact]
    public void ParseLog_EmptySubjectAndBadDate()
    {
        var g = GitOutputParser.ParseLog($"{Hash}\0not-a-date\0Name\0");
        Assert.NotNull(g);
        Assert.Null(g.CommitDate);
        Assert.Null(g.Subject);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-hash\0x\0y\0z")]
    public void ParseLog_Invalid(string? input) => Assert.Null(GitOutputParser.ParseLog(input));

    [Theory]
    [InlineData("v1.2.3-0-gabc1234", "v1.2.3", 0, false)]
    [InlineData("v1.2.3-5-gabc1234-dirty\n", "v1.2.3", 5, true)]
    [InlineData("v1.2.3-rc-1-5-gabc1234-dirty", "v1.2.3-rc-1", 5, true)]
    [InlineData("release-2024-0-gabc1234", "release-2024", 0, false)]
    public void ParseDescribe_Tagged(string input, string tag, int n, bool dirty)
    {
        var (t, c, d) = GitOutputParser.ParseDescribe(input);
        Assert.Equal(tag, t);
        Assert.Equal(n, c);
        Assert.Equal(dirty, d);
    }

    [Theory]
    [InlineData("abc1234", false)]
    [InlineData("abc1234-dirty", true)]
    public void ParseDescribe_NoTags(string input, bool dirty)
    {
        var (t, c, d) = GitOutputParser.ParseDescribe(input);
        Assert.Null(t);
        Assert.Null(c);
        Assert.Equal(dirty, d);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("garbage with spaces")]
    public void ParseDescribe_Unknown(string? input) =>
        Assert.Equal((null, null, null), GitOutputParser.ParseDescribe(input));

    [Theory]
    [InlineData("main\n", "main")]
    [InlineData("feature/x", "feature/x")]
    [InlineData("HEAD\n", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void ParseBranch(string? input, string? expected) =>
        Assert.Equal(expected, GitOutputParser.ParseBranch(input));
}
