using Bevel.Git.Internal;

namespace Bevel.Git.Tests;

public sealed class GitProcessTests
{
    [Fact]
    public void MissingExecutable_IsNotFound()
    {
        var r = GitProcess.Run(["--version"], null, TimeSpan.FromSeconds(5), 1024, "bevel-no-such-git-binary");
        Assert.True(r.NotFound);
        Assert.False(r.Ok);
    }

    [Fact]
    public void NonZeroExit_DoesNotThrow()
    {
        TestRepo.RequireGit();
        var r = GitProcess.Run(["definitely-not-a-command"], Path.GetTempPath(), TimeSpan.FromSeconds(10), 1024 * 1024);
        Assert.NotEqual(0, r.ExitCode);
        Assert.False(r.TimedOut);
        Assert.False(r.NotFound);
        Assert.False(r.Ok);
    }

    [Fact]
    public void Success_ReturnsStdout()
    {
        TestRepo.RequireGit();
        var r = GitProcess.Run(["--version"], null, TimeSpan.FromSeconds(10), 1024 * 1024);
        Assert.True(r.Ok);
        Assert.StartsWith("git version", r.Text);
    }

    [Fact]
    public void Timeout_KillsProcess()
    {
        if (OperatingSystem.IsWindows()) Assert.Skip("uses sleep");
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var r = GitProcess.Run(["30"], null, TimeSpan.FromMilliseconds(300), 1024, "sleep");
        Assert.True(r.TimedOut);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(15));
    }

    [Fact]
    public void OutputOverCap_IsTruncated()
    {
        if (OperatingSystem.IsWindows()) Assert.Skip("uses head");
        var r = GitProcess.Run(["-c", "1000000", "/dev/zero"], null, TimeSpan.FromSeconds(20), 1000, "head");
        Assert.True(r.Truncated);
        Assert.Empty(r.Stdout);
    }
}
