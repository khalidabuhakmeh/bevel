using Bevel.Docs.Data;
using Xunit;

namespace Bevel.Docs.Tests;

public sealed class GitDatesTests
{
    private const string Sample =
        "\0" + "2026-03-02T10:00:00+01:00\n\ndocs/Bevel.Docs/Data/Docs/a/one.md\ndocs\\Bevel.Docs\\Data\\Docs\\a\\two.md\n\n" +
        "\0" + "2026-02-01T09:30:00+00:00\n\ndocs/Bevel.Docs/Data/Docs/a/one.md\n\n" +
        "\0" + "not-a-date\n\ndocs/Bevel.Docs/Data/Docs/skipped.md\n\n" +
        "\0" + "2026-01-05T08:00:00+00:00\n\ndocs/Bevel.Docs/Data/Docs/a/one.md\n";

    [Fact]
    public void Parser_keeps_oldest_and_newest_commit_per_path_and_normalizes_separators()
    {
        var map = DocsGitDates.Parse(Sample);
        var one = map["docs/Bevel.Docs/Data/Docs/a/one.md"];
        Assert.Equal(DateTimeOffset.Parse("2026-01-05T08:00:00+00:00"), one.First);
        Assert.Equal(DateTimeOffset.Parse("2026-03-02T10:00:00+01:00"), one.Last);
        var two = map["docs/Bevel.Docs/Data/Docs/a/two.md"];
        Assert.Equal(two.First, two.Last);
        Assert.False(map.ContainsKey("docs/Bevel.Docs/Data/Docs/skipped.md"));
    }

    [Fact]
    public void Parser_handles_empty_output()
    {
        Assert.Empty(DocsGitDates.Parse(""));
    }

    [Fact]
    public void Missing_git_or_repo_gives_an_empty_map_without_throwing()
    {
        var logs = new List<string>();
        Assert.Empty(DocsGitDates.Load(Path.GetTempPath(), logs.Add, git: "definitely-not-a-git-binary"));
        Assert.Single(logs);
        Assert.Empty(DocsGitDates.Load(null));
        Assert.Empty(DocsGitDates.Load("/definitely/not/a/dir"));
    }

    [Fact]
    public void Build_maps_dates_onto_pages_and_diagnostic_pages_use_diagnostics_yml()
    {
        var first = DateTimeOffset.Parse("2026-01-01T00:00:00Z");
        var last = DateTimeOffset.Parse("2026-02-01T00:00:00Z");
        var seen = new List<string>();
        var pages = DocsBuild.Build(Pages.Sample(), null, new CollectingDiagnostics(), dateOf: p =>
        {
            seen.Add(p);
            return p.EndsWith("a/alpha.md", StringComparison.Ordinal) ? (first, last) : null;
        });
        var alpha = pages.Single(p => p.SourcePath == "a/alpha.md");
        Assert.Equal(first, alpha.Published);
        Assert.Equal(last, alpha.Modified);
        Assert.Null(pages.Single(p => p.SourcePath == "a/zeta.md").Published);
        Assert.Contains("docs/Bevel.Docs/Data/Docs/a/alpha.md", seen);
    }

    [Fact]
    public void Build_without_a_date_source_leaves_dates_empty()
    {
        Assert.All(Pages.Build(Pages.Sample()), p => { Assert.Null(p.Published); Assert.Null(p.Modified); });
    }
}

public sealed class GitDatesBoundedReadTests
{
    private sealed class Endless : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) { Array.Fill(buffer, (byte)'x', offset, count); return count; }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    [Fact]
    public async Task Oversized_input_stops_at_the_limit_and_calls_onLimit()
    {
        var called = 0;
        var (data, exceeded) = await DocsGitDates.ReadBoundedAsync(new Endless(), 100_000, () => called++, TestContext.Current.CancellationToken);
        Assert.True(exceeded);
        Assert.Empty(data);
        Assert.Equal(1, called);
    }

    [Fact]
    public async Task Input_within_the_limit_is_returned_whole()
    {
        var (data, exceeded) = await DocsGitDates.ReadBoundedAsync(new MemoryStream(new byte[1000]), 1000, null, TestContext.Current.CancellationToken);
        Assert.False(exceeded);
        Assert.Equal(1000, data.Length);
    }

    private static string Script(string body)
    {
        var path = Path.Combine(Path.GetTempPath(), "fake-git-" + Guid.NewGuid().ToString("N") + ".sh");
        File.WriteAllText(path, "#!/bin/sh\n" + body + "\n");
        if (!OperatingSystem.IsWindows()) // callers skip on Windows; the guard also satisfies CA1416
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        return path;
    }

    [Fact]
    public void A_git_that_floods_stdout_is_killed_and_gives_an_empty_map()
    {
        if (OperatingSystem.IsWindows()) return;
        var script = Script("while true; do echo xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx; done");
        try
        {
            var logs = new List<string>();
            var sw = System.Diagnostics.Stopwatch.StartNew();
            Assert.Empty(DocsGitDates.Load(Path.GetTempPath(), logs.Add, script, TimeSpan.FromSeconds(8)));
            Assert.True(sw.Elapsed < TimeSpan.FromSeconds(8));
            Assert.Contains(logs, l => l.Contains("too much output"));
        }
        finally { File.Delete(script); }
    }

    [Fact]
    public void A_git_that_hangs_is_killed_at_the_timeout()
    {
        if (OperatingSystem.IsWindows()) return;
        var script = Script("sleep 30");
        try
        {
            var logs = new List<string>();
            var sw = System.Diagnostics.Stopwatch.StartNew();
            Assert.Empty(DocsGitDates.Load(Path.GetTempPath(), logs.Add, script, TimeSpan.FromMilliseconds(500)));
            Assert.True(sw.Elapsed < TimeSpan.FromSeconds(10));
            Assert.Contains(logs, l => l.Contains("timed out"));
        }
        finally { File.Delete(script); }
    }
}
