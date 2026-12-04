using Bevel.Pagefind.Internal;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Bevel.Pagefind.Tests;

public sealed class PagefindExportStepTests
{
    private sealed class FakeResolver : IPagefindBinaryResolver
    {
        public ValueTask<PagefindBinary> ResolveAsync(CancellationToken ct) => ValueTask.FromResult(new PagefindBinary("/fake/pagefind", "1.6.0", PagefindTrust.Pinned));
    }

    private sealed class FakeRunner(Func<CancellationToken, PagefindRunResult>? run = null) : IPagefindProcessRunner
    {
        public int Calls;
        public string? Exe;
        public IReadOnlyList<string>? Args;
        public Task<PagefindRunResult> RunAsync(string executable, IReadOnlyList<string> arguments, TimeSpan timeout, CancellationToken ct)
        {
            Calls++; Exe = executable; Args = arguments;
            return Task.FromResult(run?.Invoke(ct) ?? new PagefindRunResult(0, false, []));
        }
    }

    private sealed class Retention : IPagefindIndexRetention
    {
        public (string, string)? Called;
        public PagefindIndexBuild? Build;
        public Task RetainAsync(PagefindIndexBuild build, CancellationToken ct) { Build = build; Called = (build.OutputDirectory, build.BundleDirectory); return Task.CompletedTask; }
    }

    private static (PagefindExportStep Step, FakeRunner Runner, Retention Ret) Make(BevelPagefindOptions o, FakeRunner? runner = null)
    {
        runner ??= new FakeRunner();
        var ret = new Retention();
        return (new PagefindExportStep(Microsoft.Extensions.Options.Options.Create(o), new FakeResolver(), runner, ret, NullLogger<PagefindExportStep>.Instance), runner, ret);
    }

    private static BevelExportContext Ctx(string dir) => new(dir, "/bevel", null, [], null!, null!);

    [Fact]
    public async Task Builds_exact_argument_list()
    {
        var o = new BevelPagefindOptions { RootSelector = "main", Glob = "**/*.html", ForceLanguage = "en" };
        o.ExcludeSelectors.Add("nav"); o.ExcludeSelectors.Add(".a, .b");
        o.AdditionalArguments.Add("--verbose");
        var (step, runner, ret) = Make(o);
        var dir = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "site"));
        await step.RunAsync(Ctx(dir), CancellationToken.None);
        Assert.Equal("/fake/pagefind", runner.Exe);
        Assert.Equal(["--site", dir, "--output-subdir", "pagefind", "--root-selector", "main",
            "--exclude-selectors", "nav", "--exclude-selectors", ".a, .b", "--glob", "**/*.html", "--force-language", "en", "--verbose"], runner.Args);
        Assert.Equal((dir, Path.Combine(dir, "pagefind")), ret.Called);
    }

    [Fact]
    public async Task Retention_receives_the_resolvers_version_and_trust()
    {
        var (step, _, ret) = Make(new BevelPagefindOptions());
        await step.RunAsync(Ctx(Path.GetFullPath(Path.Combine(Path.GetTempPath(), "site"))), CancellationToken.None);
        Assert.Equal("1.6.0", ret.Build!.Version);
        Assert.Equal(PagefindTrust.Pinned, ret.Build.Trust);
    }

    [Fact]
    public async Task Default_arguments_are_only_the_managed_site_and_subdir()
    {
        var (step, runner, _) = Make(new BevelPagefindOptions { OutputSubdirectory = "idx" });
        var dir = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "site"));
        await step.RunAsync(Ctx(dir), CancellationToken.None);
        Assert.Equal(["--site", dir, "--output-subdir", "idx"], runner.Args);
    }

    [Fact]
    public void Each_exclude_selector_is_its_own_flag_in_order()
    {
        var o = new BevelPagefindOptions();
        foreach (var x in new[] { "a", "b", "c" }) o.ExcludeSelectors.Add(x);
        var args = PagefindArguments.Build(o, "/x");
        Assert.Equal(3, args.Count(a => a == "--exclude-selectors"));
        Assert.Equal(["--exclude-selectors", "a", "--exclude-selectors", "b", "--exclude-selectors", "c"], args.Skip(4));
    }

    [Fact]
    public async Task Disabled_does_not_run()
    {
        var (step, runner, ret) = Make(new BevelPagefindOptions { Enabled = false });
        await step.RunAsync(Ctx(Path.GetTempPath()), CancellationToken.None);
        Assert.Equal(0, runner.Calls);
        Assert.Null(ret.Called);
    }

    [Fact]
    public async Task Non_zero_exit_throws_bevel114_with_stderr_and_skips_retention()
    {
        var (step, _, ret) = Make(new BevelPagefindOptions(), new FakeRunner(_ => new PagefindRunResult(3, false, ["boom"])));
        var ex = await Assert.ThrowsAsync<BevelPagefindException>(() => step.RunAsync(Ctx(Path.GetTempPath()), CancellationToken.None));
        Assert.Equal("BEVEL114", ex.Code);
        Assert.Contains("code 3", ex.Message);
        Assert.Contains("boom", ex.Message);
        Assert.Null(ret.Called);
    }

    [Fact]
    public async Task Timeout_throws_bevel114()
    {
        var (step, _, _) = Make(new BevelPagefindOptions(), new FakeRunner(_ => new PagefindRunResult(-1, true, [])));
        var ex = await Assert.ThrowsAsync<BevelPagefindException>(() => step.RunAsync(Ctx(Path.GetTempPath()), CancellationToken.None));
        Assert.Equal("BEVEL114", ex.Code);
        Assert.Contains("did not finish", ex.Message);
    }

    [Fact]
    public async Task Cancellation_propagates()
    {
        var (step, _, _) = Make(new BevelPagefindOptions(), new FakeRunner(ct => { ct.ThrowIfCancellationRequested(); return new PagefindRunResult(0, false, []); }));
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => step.RunAsync(Ctx(Path.GetTempPath()), cts.Token));
    }

    [Fact]
    public async Task Escaping_subdirectory_is_refused_even_if_validator_is_bypassed()
    {
        var (step, runner, _) = Make(new BevelPagefindOptions { OutputSubdirectory = ".." });
        await Assert.ThrowsAsync<BevelPagefindException>(() => step.RunAsync(Ctx(Path.GetTempPath()), CancellationToken.None));
        Assert.Equal(0, runner.Calls);
    }

    private static async Task AssertLinkRejected(Action<string> arrange)
    {
        var dir = Path.Combine(Path.GetTempPath(), "bevel-pf-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            try { arrange(dir); }
            catch (Exception e) when (e is UnauthorizedAccessException or IOException or PlatformNotSupportedException) { return; } // symlinks not permitted
            var (step, runner, _) = Make(new BevelPagefindOptions());
            var ex = await Assert.ThrowsAsync<BevelPagefindException>(() => step.RunAsync(Ctx(dir), CancellationToken.None));
            Assert.Equal("BEVEL114", ex.Code);
            Assert.Contains("contains a link", ex.Message);
            Assert.Equal(0, runner.Calls);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public Task Bundle_directory_symlink_is_rejected() => AssertLinkRejected(dir =>
    {
        var target = Directory.CreateDirectory(Path.Combine(dir, "elsewhere")).FullName;
        Directory.CreateSymbolicLink(Path.Combine(dir, "pagefind"), target);
    });

    [Fact]
    public Task Nested_file_symlink_is_rejected() => AssertLinkRejected(dir =>
    {
        var sub = Directory.CreateDirectory(Path.Combine(dir, "pagefind", "deep")).FullName;
        var f = Path.Combine(dir, "real.txt");
        File.WriteAllText(f, "x");
        File.CreateSymbolicLink(Path.Combine(sub, "link.txt"), f);
    });

    [Fact]
    public async Task Existing_plain_bundle_is_allowed()
    {
        var dir = Path.Combine(Path.GetTempPath(), "bevel-pf-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(dir, "pagefind", "sub"));
        File.WriteAllText(Path.Combine(dir, "pagefind", "sub", "a.pf_meta"), "x");
        try
        {
            var (step, runner, _) = Make(new BevelPagefindOptions());
            await step.RunAsync(Ctx(dir), CancellationToken.None);
            Assert.Equal(1, runner.Calls);
        }
        finally { Directory.Delete(dir, true); }
    }
}

public sealed class PagefindValidatorSecurityTests
{
    private static List<string> Errors(Action<BevelPagefindOptions> set)
    {
        var o = new BevelPagefindOptions(); set(o); return PagefindOptionsValidator.Errors(o);
    }

    [Theory]
    [InlineData("--site=/x")] [InlineData("--output-path=/x")] [InlineData("--service")] [InlineData("--serve")]
    [InlineData("--glob=*.html")] [InlineData("--exclude-selectors=a")]
    [InlineData("/etc")] [InlineData("value")] [InlineData("-v")] [InlineData("")]
    public void Bad_additional_arguments_rejected(string arg) => Assert.NotEmpty(Errors(o => o.AdditionalArguments.Add(arg)));

    [Fact]
    public void Verbose_with_value_form_allowed() => Assert.Empty(Errors(o => o.AdditionalArguments.Add("--logfile=x.log")));

    [Theory]
    [InlineData(".")] [InlineData("..")] [InlineData("a/b")] [InlineData("a\\b")] [InlineData("a b")] [InlineData("é")]
    public void Bad_subdirectory_rejected(string s) => Assert.NotEmpty(Errors(o => o.OutputSubdirectory = s));

    [Theory]
    [InlineData("pagefind")] [InlineData("_search-1.x")]
    public void Good_subdirectory_allowed(string s) => Assert.Empty(Errors(o => o.OutputSubdirectory = s));
}

public sealed class PagefindProcessRunnerTests
{
    [Theory]
    [InlineData(false, new[] { "PAGEFIND_SITE", "KEEP", "pagefind_x" }, new[] { "KEEP", "pagefind_x" })]
    [InlineData(true, new[] { "PAGEFIND_SITE", "KEEP", "pagefind_x" }, new[] { "KEEP" })]
    public void Scrub_removes_pagefind_variables(bool insensitive, string[] keys, string[] expected)
    {
        var env = keys.ToDictionary(k => k, _ => (string?)"v");
        PagefindProcessRunner.ScrubEnvironment(env, insensitive);
        Assert.Equal(expected.Order(), env.Keys.Order());
    }

    [Fact]
    public void Truncate_limits_line_length() => Assert.Equal(500, PagefindProcessRunner.Truncate(new string('x', 900)).Length);

    private static string? DotnetPath()
    {
        var exe = OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet";
        var root = Environment.GetEnvironmentVariable("DOTNET_ROOT");
        var candidates = new[] { root, Path.GetDirectoryName(Environment.ProcessPath) }.Where(static p => p is not null);
        return candidates.Select(p => Path.Combine(p!, exe)).FirstOrDefault(File.Exists)
            ?? Environment.GetEnvironmentVariable("PATH")?.Split(Path.PathSeparator).Select(p => Path.Combine(p, exe)).FirstOrDefault(File.Exists);
    }

    [Fact]
    public async Task Real_process_exit_zero_and_nonzero()
    {
        var dotnet = DotnetPath();
        if (dotnet is null) return;
        var runner = new PagefindProcessRunner(NullLogger<PagefindProcessRunner>.Instance);
        var ok = await runner.RunAsync(dotnet, ["--version"], TimeSpan.FromSeconds(60), CancellationToken.None);
        Assert.Equal(0, ok.ExitCode);
        var bad = await runner.RunAsync(dotnet, ["--no-such-option-xyz"], TimeSpan.FromSeconds(60), CancellationToken.None);
        Assert.NotEqual(0, bad.ExitCode);
        Assert.False(bad.TimedOut);
    }

    [Fact]
    public async Task Real_process_cancellation_throws()
    {
        var dotnet = DotnetPath();
        if (dotnet is null) return;
        var runner = new PagefindProcessRunner(NullLogger<PagefindProcessRunner>.Instance);
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(1));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => runner.RunAsync(dotnet, ["--info"], TimeSpan.FromSeconds(60), cts.Token));
    }
}
