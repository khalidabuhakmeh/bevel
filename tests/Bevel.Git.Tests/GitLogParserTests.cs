using System.Text;
using Bevel.Git.Internal;

namespace Bevel.Git.Tests;

public sealed class GitLogParserTests
{
    private static string Dates(string sha, string date, params string[] status)
    {
        return "\u0001" + sha + "\0" + date + "\0\0" + Status(status);
    }

    private static string Full(string sha, string date, string name, string email, string co, params string[] status)
    {
        return "\u0001" + sha + "\0" + date + "\0" + name + "\0" + email + "\0" + co + "\0\0" + Status(status);
    }

    // status tokens: "M", "path" pairs flattened; first token gets the "\n" git emits.
    private static string Status(string[] t)
    {
        var sb = new StringBuilder();
        for (var i = 0; i < t.Length; i++) sb.Append(i == 0 ? "\n" : "").Append(t[i]).Append('\0');
        return sb.ToString();
    }

    private static readonly DateTimeOffset D1 = DateTimeOffset.Parse("2020-01-01T00:00:00+00:00");
    private static readonly DateTimeOffset D2 = DateTimeOffset.Parse("2021-01-01T00:00:00+00:00");
    private static readonly DateTimeOffset D3 = DateTimeOffset.Parse("2022-01-01T00:00:00+00:00");

    [Fact]
    public void Normal_FirstSightingIsLastModified_LastIsCreated()
    {
        var z = Dates("c3", "2022-01-01T00:00:00+00:00", "M", "a.md") + Dates("c1", "2020-01-01T00:00:00+00:00", "A", "a.md");
        var m = GitLogParser.Parse(z, false);
        var f = m["a.md"];
        Assert.Equal(D1, f.Created);
        Assert.Equal(D3, f.LastModified);
        Assert.Equal("c3", f.LastCommitSha);
        Assert.Empty(f.Contributors);
    }

    [Fact]
    public void NonAscii_Paths()
    {
        var z = Dates("c1", "2020-01-01T00:00:00+00:00", "A", "café.md", "A", "文档/说明.md", "A", "a b\t\"q\".md");
        var m = GitLogParser.Parse(z, false);
        Assert.Contains("café.md", m.Keys);
        Assert.Contains("文档/说明.md", m.Keys);
        Assert.Contains("a b\t\"q\".md", m.Keys);
    }

    [Fact]
    public void NfdPath_IsNormalizedToNfc()
    {
        var z = Dates("c1", "2020-01-01T00:00:00+00:00", "A", "cafe\u0301.md");
        Assert.Contains("caf\u00e9.md", GitLogParser.Parse(z, false).Keys);
    }

    [Fact]
    public void Deleted_DoesNotCreateRecord_AndOlderHistoryIsHidden()
    {
        var z = Dates("c2", "2021-01-01T00:00:00+00:00", "D", "gone.md") + Dates("c1", "2020-01-01T00:00:00+00:00", "A", "gone.md", "A", "kept.md");
        var m = GitLogParser.Parse(z, false);
        Assert.DoesNotContain("gone.md", m.Keys);
        Assert.Contains("kept.md", m.Keys);
    }

    [Fact]
    public void EmptyAndGarbage_ReturnEmpty()
    {
        Assert.Empty(GitLogParser.Parse("", false));
        Assert.Empty(GitLogParser.Parse("junk", true));
        Assert.Empty(GitLogParser.Parse("\0\0\0", false));
    }

    [Fact]
    public void CommitWithoutFiles_IsSkipped()
    {
        var z = Dates("c2", "2021-01-01T00:00:00+00:00") + Dates("c1", "2020-01-01T00:00:00+00:00", "A", "a.md");
        Assert.Equal(D1, GitLogParser.Parse(z, false)["a.md"].LastModified);
    }

    [Fact]
    public void Truncated_KeepsWhatParsed_NeverThrows()
    {
        var good = Dates("c2", "2021-01-01T00:00:00+00:00", "A", "a.md");
        foreach (var tail in new[] { "\u0001c1", "\u0001c1\0", "\u0001c1\02020-01-01T00:00:00+00:00\0\0\nR100\0old", "\u0001c1\0not-a-date\0\0\nM\0x.md\0" })
        {
            var m = GitLogParser.Parse(good + tail, false);
            Assert.Contains("a.md", m.Keys);
            Assert.DoesNotContain("x.md", m.Keys);
        }

        var m2 = GitLogParser.Parse(Full("c1", "2020-01-01T00:00:00+00:00", "A", "a@x.com", "", "M", "a.md").Substring(0, 30), true);
        Assert.Empty(m2);
    }

    private static IReadOnlyList<GitContributor> C(string z, GitContributorOptions? o = null, string file = "a.md")
    {
        return GitLogParser.Parse(z, true, o)[file].Contributors;
    }

    [Fact]
    public void Contributors_DedupeByEmailIgnoreCase_MostRecentName()
    {
        var z = Full("c2", "2021-01-01T00:00:00+00:00", "Ann Smith", "ANN@x.com", "", "M", "a.md")
                + Full("c1", "2020-01-01T00:00:00+00:00", "ann", "ann@x.com", "", "A", "a.md");
        var c = Assert.Single(C(z));
        Assert.Equal(new GitContributor("Ann Smith", "ANN@x.com", 2), c);
    }

    [Fact]
    public void Contributors_EmptyEmail_FallsBackToName()
    {
        var z = Full("c2", "2021-01-01T00:00:00+00:00", "Ann", "", "", "M", "a.md")
                + Full("c1", "2020-01-01T00:00:00+00:00", "Ann", "", "", "A", "a.md")
                + Full("c0", "2019-01-01T00:00:00+00:00", "Bob", "", "", "A", "a.md");
        var c = C(z);
        Assert.Equal(["Ann", "Bob"], c.Select(x => x.Name));
        Assert.Equal(2, c[0].Commits);
        Assert.All(c, x => Assert.Equal("", x.Email));
    }

    [Fact]
    public void CoAuthors_Counted_AndDroppedWhenDisabled()
    {
        var z = Full("c1", "2020-01-01T00:00:00+00:00", "Ann", "ann@x.com", "Bob <bob@x.com>\u001fCy <cy@x.com>", "A", "a.md");
        Assert.Equal(3, C(z).Count);
        var c = C(z, new GitContributorOptions(IncludeCoAuthors: false));
        Assert.Equal("Ann", Assert.Single(c).Name);
    }

    [Fact]
    public void MalformedTrailers_Ignored()
    {
        var z = Full("c1", "2020-01-01T00:00:00+00:00", "Ann", "ann@x.com", "garbage\u001f<only@x.com>\u001fNo Close <x@x.com\u001fEmpty <>\u001fOk <ok@x.com>", "A", "a.md");
        Assert.Equal(["Ann", "Ok"], C(z).Select(x => x.Name));
    }

    [Fact]
    public void AuthorAlsoCoAuthor_CountsOnce()
    {
        var z = Full("c1", "2020-01-01T00:00:00+00:00", "Ann", "ann@x.com", "Ann <ANN@x.com>", "A", "a.md");
        Assert.Equal(1, Assert.Single(C(z)).Commits);
    }

    [Fact]
    public void Bots_ExcludedByDefault_KeptWhenDisabled()
    {
        var z = Full("c1", "2020-01-01T00:00:00+00:00", "dependabot[bot]", "49699333+dependabot[bot]@users.noreply.github.com", "Real <r@x.com>\u001fWeb <noreply@github.com>\u001fRenovate[BOT] <z@x.com>", "A", "a.md");
        Assert.Equal(["Real"], C(z).Select(x => x.Name));
        Assert.Equal(4, C(z, new GitContributorOptions(ExcludeBots: false)).Count);
    }

    [Fact]
    public void Bots_ByEmailOnly()
    {
        var z = Full("c1", "2020-01-01T00:00:00+00:00", "App", "1+app[bot]@users.noreply.github.com", "", "A", "a.md");
        Assert.Empty(C(z));
    }

    [Fact]
    public void Ordering_CommitsDesc_ThenEarliest_ThenName()
    {
        var z = Full("c4", "2023-01-01T00:00:00+00:00", "Zed", "zed@x.com", "", "M", "a.md")
                + Full("c3", "2022-01-01T00:00:00+00:00", "Amy", "amy@x.com", "", "M", "a.md")
                + Full("c2", "2021-01-01T00:00:00+00:00", "Bob", "bob@x.com", "", "M", "a.md")
                + Full("c1", "2020-01-01T00:00:00+00:00", "Bob", "bob@x.com", "", "A", "a.md");
        // Bob 2 commits first; Zed and Amy 1 each, earliest 2023 vs 2022 -> Amy, Zed.
        Assert.Equal(["Bob", "Amy", "Zed"], C(z).Select(x => x.Name));
        // Same commit date -> name ordinal.
        var z2 = Full("c2", "2021-01-01T00:00:00+00:00", "Zed", "z@x.com", "Amy <a@x.com>", "A", "a.md");
        Assert.Equal(["Amy", "Zed"], C(z2).Select(x => x.Name));
    }

    [Fact]
    public void MaxContributors_TruncatesAfterOrdering()
    {
        var z = Full("c3", "2022-01-01T00:00:00+00:00", "Zed", "z@x.com", "", "M", "a.md")
                + Full("c2", "2021-01-01T00:00:00+00:00", "Bob", "b@x.com", "", "M", "a.md")
                + Full("c1", "2020-01-01T00:00:00+00:00", "Bob", "b@x.com", "", "A", "a.md");
        Assert.Equal("Bob", Assert.Single(C(z, new GitContributorOptions(MaxContributors: 1))).Name);
    }

    [Fact]
    public void NonAsciiNames_RoundTrip()
    {
        var z = Full("c1", "2020-01-01T00:00:00+00:00", "José 李雷", "jose@x.com", "Zoë <z@x.com>", "A", "a.md");
        Assert.Equal(["José 李雷", "Zoë"], C(z).Select(x => x.Name));
    }

    [Fact]
    public void Rename_CarriesCreatedAndContributors_AcrossChain()
    {
        var z = Full("c4", "2023-01-01T00:00:00+00:00", "Cy", "cy@x.com", "", "M", "c.md")
                + Full("c3", "2022-01-01T00:00:00+00:00", "Bob", "bob@x.com", "", "R100", "b.md", "c.md")
                + Full("c2", "2021-01-01T00:00:00+00:00", "Bob", "bob@x.com", "", "R095", "a.md", "b.md")
                + Full("c1", "2020-01-01T00:00:00+00:00", "Ann", "ann@x.com", "", "A", "a.md");
        var m = GitLogParser.Parse(z, true);
        Assert.Equal(["c.md"], m.Keys.ToArray());
        var f = m["c.md"];
        Assert.Equal(D1, f.Created);
        Assert.Equal(DateTimeOffset.Parse("2023-01-01T00:00:00+00:00"), f.LastModified);
        Assert.Equal(["Bob", "Ann", "Cy"], f.Contributors.Select(x => x.Name));
        Assert.Equal(2, f.Contributors[0].Commits);
    }

    [Fact]
    public void Rename_OldPathNotReported_WhenOutOfScopeOldMissing()
    {
        // Old path never logged (moved in from outside the scope): Created restarts at the rename.
        var z = Dates("c2", "2021-01-01T00:00:00+00:00", "R100", "outside.md", "in.md");
        var f = GitLogParser.Parse(z, false)["in.md"];
        Assert.Equal(D2, f.Created);
    }

    [Fact]
    public void TypeChange_TreatedAsModification()
    {
        var z = Dates("c1", "2020-01-01T00:00:00+00:00", "T", "a.md");
        Assert.Contains("a.md", GitLogParser.Parse(z, false).Keys);
    }
}
