using System.Diagnostics;

namespace Bevel.Ecommerce.UiTests;

/// <summary>Plain (no browser, no fixture) tests: run in the CI build job.</summary>
public sealed class ProcTests
{
    [Fact]
    public async Task Returns_promptly_when_a_grandchild_keeps_the_pipes_open()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "POSIX shell required");
        var sw = Stopwatch.StartNew();
        var r = await Proc.TryRunAsync("sh", "-c \"echo hi; sleep 60 & exit 0\"", ".", new(),
            timeout: TimeSpan.FromSeconds(30), drainGrace: TimeSpan.FromSeconds(1));
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(10), $"took {sw.Elapsed}");
        Assert.Equal(0, r.ExitCode);
        Assert.Contains("hi", r.Output);
        Assert.Contains("still open", r.Output);
    }

    [Fact]
    public async Task Kills_a_child_that_never_exits_and_reports_output_so_far()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "POSIX shell required");
        var sw = Stopwatch.StartNew();
        var r = await Proc.TryRunAsync("sh", "-c \"echo started; sleep 60\"", ".", new(),
            timeout: TimeSpan.FromSeconds(1), drainGrace: TimeSpan.FromSeconds(2));
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(10), $"took {sw.Elapsed}");
        Assert.NotEqual(0, r.ExitCode);
        Assert.Contains("started", r.Output);
        Assert.Contains("timed out", r.Output);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Proc.RunAsync("sh", "-c \"sleep 60\"", ".", new(), timeout: TimeSpan.FromSeconds(1)));
    }
}
