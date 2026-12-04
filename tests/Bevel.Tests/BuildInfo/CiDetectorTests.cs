using Bevel.Prebuild.BuildInfo;
using Xunit;

namespace Bevel.Tests.BuildInfo;

public sealed class CiDetectorTests
{
    private static Dictionary<string, string?> Env(params (string, string)[] kv) =>
        kv.ToDictionary(x => x.Item1, x => (string?)x.Item2);

    private const string Sha = "0123456789abcdef0123456789abcdef01234567";

    [Fact]
    public void GitHub_Tag()
    {
        var d = CiDetector.Detect(Env(("GITHUB_ACTIONS", "true"), ("GITHUB_RUN_NUMBER", "7"), ("GITHUB_RUN_ID", "99"),
            ("GITHUB_SERVER_URL", "https://github.com"), ("GITHUB_REPOSITORY", "o/r"), ("GITHUB_REF_TYPE", "tag"),
            ("GITHUB_REF_NAME", "v1.0.0"), ("GITHUB_SHA", Sha)));
        Assert.NotNull(d);
        Assert.Equal(new CiModel("GitHub", "7", "99", "https://github.com/o/r/actions/runs/99"), d.Ci);
        Assert.Equal("v1.0.0", d.Tag);
        Assert.Null(d.Branch);
        Assert.Equal(Sha, d.Sha);
    }

    [Fact]
    public void GitHub_Branch()
    {
        var d = CiDetector.Detect(Env(("GITHUB_ACTIONS", "true"), ("GITHUB_REF_TYPE", "branch"),
            ("GITHUB_REF_NAME", "main")));
        Assert.Equal("main", d!.Branch);
        Assert.Null(d.Tag);
    }

    [Fact]
    public void Azure()
    {
        var d = CiDetector.Detect(Env(("TF_BUILD", "True"), ("BUILD_BUILDNUMBER", "20240101.2"), ("BUILD_BUILDID", "55"),
            ("SYSTEM_COLLECTIONURI", "https://dev.azure.com/org/"), ("SYSTEM_TEAMPROJECT", "proj"),
            ("BUILD_SOURCEBRANCH", "refs/heads/main"), ("BUILD_SOURCEVERSION", Sha)));
        Assert.Equal("AzureDevOps", d!.Ci.Provider);
        Assert.Equal("20240101.2", d.Ci.RunNumber);
        Assert.Equal("https://dev.azure.com/org/proj/_build/results?buildId=55", d.Ci.RunUrl);
        Assert.Equal("main", d.Branch);
        var t = CiDetector.Detect(Env(("TF_BUILD", "True"), ("BUILD_SOURCEBRANCH", "refs/tags/v2")));
        Assert.Equal("v2", t!.Tag);
    }

    [Fact]
    public void GitLab()
    {
        var d = CiDetector.Detect(Env(("GITLAB_CI", "true"), ("CI_PIPELINE_IID", "3"), ("CI_PIPELINE_ID", "300"),
            ("CI_PIPELINE_URL", "https://gitlab.com/o/r/-/pipelines/300"), ("CI_COMMIT_TAG", "v3"), ("CI_COMMIT_SHA", Sha)));
        Assert.Equal(new CiModel("GitLab", "3", "300", "https://gitlab.com/o/r/-/pipelines/300"), d!.Ci);
        Assert.Equal("v3", d.Tag);
    }

    [Fact]
    public void Generic_And_None()
    {
        Assert.Equal("CI", CiDetector.Detect(Env(("CI", "true")))!.Ci.Provider);
        Assert.Null(CiDetector.Detect(Env()));
        Assert.Null(CiDetector.Detect(Env(("CI", "false"))));
    }

    [Fact]
    public void Merge_GitWins()
    {
        var git = new GitModel(Hash: new string('a', 40), Tag: "v1", CommitsSinceTag: 2, Branch: "dev");
        var ci = new CiDetection(new CiModel("GitHub", null, null, null), "v9", "main", Sha);
        var m = CiDetector.Merge(git, ci);
        Assert.Equal(git, m);
    }

    [Fact]
    public void Merge_ShallowClone_CiFillsGaps()
    {
        var git = new GitModel(Hash: null, IsDirty: false);
        var ci = new CiDetection(new CiModel("GitHub", null, null, null), "v1.0.0", "main", Sha);
        var m = CiDetector.Merge(git, ci);
        Assert.Equal(Sha, m.Hash);
        Assert.Equal("v1.0.0", m.Tag);
        Assert.Equal(0, m.CommitsSinceTag);
        Assert.Equal("main", m.Branch);
        Assert.False(m.IsDirty);
    }

    [Fact]
    public void Merge_IgnoresInvalidCiSha()
    {
        var m = CiDetector.Merge(GitModel.Empty, new CiDetection(new CiModel("CI", null, null, null), Sha: "zzz\"; evil"));
        Assert.Null(m.Hash);
    }

    [Fact]
    public void Merge_NoCi_Unchanged()
    {
        var git = new GitModel(Tag: "t");
        Assert.Same(git, CiDetector.Merge(git, null));
    }
}
