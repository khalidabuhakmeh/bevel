using Bevel.Prebuild.BuildInfo;
using Xunit;

namespace Bevel.Tests.BuildInfo;

public sealed class BuildInfoCommandTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"bevel-buildinfo-{Guid.NewGuid():N}");

    public BuildInfoCommandTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch { /* best effort */ }
    }

    private static readonly Dictionary<string, string?> NoEnv = new();

    private string Out => Path.Combine(_dir, "obj", "bevel", "BevelBuildInfo.g.cs");

    private string[] Args(string projectDir, string enabled = "true") =>
    [
        "--enabled", enabled, "--project-dir", projectDir, "--output-file", Out, "--namespace", "N",
        "--interface-name", "ISiteData", "--class-name", "SiteData", "--version", "1.0.0",
        "--sdk-version", "10.0.100", "--target-framework", "net10.0", "--bevel-version", "0.1.0"
    ];

    private static bool GitAvailable()
    {
        try
        {
            return GitRunner.RunAsync(Path.GetTempPath(), ["--version"]).GetAwaiter().GetResult() is not null;
        }
        catch { return false; }
    }

    [Fact]
    public async Task NonGitDirectory_ExitsZero_WithNullGitFields()
    {
        var work = Path.Combine(_dir, "work");
        Directory.CreateDirectory(work);
        var w = new StringWriter();
        var code = await BuildInfoCommand.RunAsync(Args(work), w, environment: NoEnv);

        Assert.Equal(0, code);
        var text = await File.ReadAllTextAsync(Out, TestContext.Current.CancellationToken);
        Assert.Contains("Enabled = true", text);
        Assert.Contains("Hash = null", text);
        Assert.Contains("CommitDate = null", text);
        Assert.Contains("Version = \"1.0.0\"", text);
        Assert.Contains("bevel: build info: git unavailable", w.ToString());
    }

    [Fact]
    public async Task MissingGitExecutable_ExitsZero_WritesFile()
    {
        var code = await BuildInfoCommand.RunAsync(Args(_dir), new StringWriter(),
            gitExecutable: "definitely-not-git-" + Guid.NewGuid().ToString("N"), environment: NoEnv);
        Assert.Equal(0, code);
        Assert.Contains("Hash = null", await File.ReadAllTextAsync(Out, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Disabled_SkipsGit()
    {
        var w = new StringWriter();
        var code = await BuildInfoCommand.RunAsync(Args(_dir, "false"), w,
            gitExecutable: "definitely-not-git", environment: NoEnv);
        Assert.Equal(0, code);
        var text = await File.ReadAllTextAsync(Out, TestContext.Current.CancellationToken);
        Assert.Contains("Enabled = false", text);
        Assert.Contains("SdkVersion = \"10.0.100\"", text);
        Assert.DoesNotContain("Git = ", text);
        Assert.Equal("", w.ToString());
    }

    [Fact]
    public async Task SecondRun_DoesNotTouchFile()
    {
        await BuildInfoCommand.RunAsync(Args(_dir), new StringWriter(), environment: NoEnv);
        var past = DateTime.UtcNow.AddHours(-2);
        File.SetLastWriteTimeUtc(Out, past);
        var before = File.ReadAllBytes(Out);

        await BuildInfoCommand.RunAsync(Args(_dir), new StringWriter(), environment: NoEnv);

        Assert.Equal(past, File.GetLastWriteTimeUtc(Out));
        Assert.Equal(before, File.ReadAllBytes(Out));
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(Out)!, "*.tmp"));
    }

    [Fact]
    public async Task ChangedInput_RewritesFile()
    {
        await BuildInfoCommand.RunAsync(Args(_dir), new StringWriter(), environment: NoEnv);
        var past = DateTime.UtcNow.AddHours(-2);
        File.SetLastWriteTimeUtc(Out, past);
        var env = new Dictionary<string, string?> { ["CI"] = "true" };

        await BuildInfoCommand.RunAsync(Args(_dir), new StringWriter(), environment: env);

        Assert.NotEqual(past, File.GetLastWriteTimeUtc(Out));
        Assert.Contains("Provider = \"CI\"", await File.ReadAllTextAsync(Out, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task WrittenFile_HasNoBom()
    {
        await BuildInfoCommand.RunAsync(Args(_dir), new StringWriter(), environment: NoEnv);
        Assert.Equal((byte)'/', File.ReadAllBytes(Out)[0]);
    }

    [Fact]
    public async Task MissingOutputFile_ExitsZero()
    {
        var w = new StringWriter();
        Assert.Equal(1, await BuildInfoCommand.RunAsync(["--enabled", "true"], w, environment: NoEnv));
        Assert.Contains("--output-file is required", w.ToString());
    }

    [Fact]
    public async Task NamesAreSanitizedLikeTheDataGenerator()
    {
        var args = Args(_dir).Concat(["--class-name", "bad name", "--interface-name", "class", "--namespace", "My-App.x"]).ToArray();
        Assert.Equal(0, await BuildInfoCommand.RunAsync(args, new StringWriter(), environment: NoEnv));
        var text = await File.ReadAllTextAsync(Out, TestContext.Current.CancellationToken);
        Assert.Contains("namespace My_App.x;", text);
        Assert.Contains("partial interface @class", text);
        Assert.Contains("partial class bad_name", text);
    }

    [Fact]
    public async Task GitRepo_FillsHashBranchAndNormalizedUrl_WithoutLoggingUrl()
    {
        if (!GitAvailable()) return;
        var repo = Path.Combine(_dir, "repo");
        Directory.CreateDirectory(repo);
        async Task<string?> G(params string[] a) => await GitRunner.RunAsync(repo, a);
        await G("init", "-q", "-b", "main");
        await G("-c", "user.name=Ada", "-c", "user.email=a@b.c", "-c", "commit.gpgsign=false",
            "commit", "-q", "--allow-empty", "-m", "first \"commit\"");
        await G("remote", "add", "origin", "https://user:secret@github.com/o/r.git");
        var hash = (await G("rev-parse", "HEAD"))!.Trim();

        var w = new StringWriter();
        Assert.Equal(0, await BuildInfoCommand.RunAsync(Args(repo), w, environment: NoEnv));

        var text = await File.ReadAllTextAsync(Out, TestContext.Current.CancellationToken);
        Assert.Contains($"Hash = \"{hash}\"", text);
        Assert.Contains("Branch = \"main\"", text);
        Assert.Contains("RepositoryUrl = \"https://github.com/o/r\"", text);
        Assert.Contains("AuthorName = \"Ada\"", text);
        Assert.Contains("Subject = \"first \\\"commit\\\"\"", text);
        Assert.DoesNotContain("secret", text);
        Assert.DoesNotContain("secret", w.ToString());
    }

    private const string HashA = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    private const string HashB = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";

    [Fact]
    public async Task Hash_Precedence_CiShaBeatsSourceRevisionId_WhenGitHasNone()
    {
        var env = new Dictionary<string, string?>
        {
            ["GITHUB_ACTIONS"] = "true", ["GITHUB_SHA"] = HashA,
            ["GITHUB_SERVER_URL"] = "https://github.com", ["GITHUB_REPOSITORY"] = "o/r"
        };
        var args = Args(_dir).Concat(["--source-revision-id", HashB + "+meta", "--repository-url", "https://github.com/o/r"]).ToArray();
        await BuildInfoCommand.RunAsync(args, new StringWriter(), environment: env);
        var text = await File.ReadAllTextAsync(Out, TestContext.Current.CancellationToken);
        Assert.Contains($"Hash = \"{HashA}\"", text);
        Assert.DoesNotContain(HashB, text);
        // CommitUrl comes from the final hash.
        Assert.Contains($"CommitUrl = \"https://github.com/o/r/commit/{HashA}\"", text);
    }

    [Fact]
    public async Task Hash_Precedence_SourceRevisionId_IsLastResort()
    {
        var args = Args(_dir).Concat(["--source-revision-id", HashB + "+meta"]).ToArray();
        await BuildInfoCommand.RunAsync(args, new StringWriter(), environment: NoEnv);
        Assert.Contains($"Hash = \"{HashB}\"", await File.ReadAllTextAsync(Out, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Hash_Precedence_GitBeatsCiAndSourceRevisionId()
    {
        if (!GitAvailable()) return;
        var repo = Path.Combine(_dir, "repo2");
        Directory.CreateDirectory(repo);
        await GitRunner.RunAsync(repo, ["init", "-q", "-b", "main"]);
        await GitRunner.RunAsync(repo, ["-c", "user.name=A", "-c", "user.email=a@b.c", "-c", "commit.gpgsign=false", "commit", "-q", "--allow-empty", "-m", "m"]);
        var hash = (await GitRunner.RunAsync(repo, ["rev-parse", "HEAD"]))!.Trim();
        var env = new Dictionary<string, string?> { ["GITHUB_ACTIONS"] = "true", ["GITHUB_SHA"] = HashA };
        var args = Args(repo).Concat(["--source-revision-id", HashB]).ToArray();
        await BuildInfoCommand.RunAsync(args, new StringWriter(), environment: env);
        Assert.Contains($"Hash = \"{hash}\"", await File.ReadAllTextAsync(Out, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("ghp_SECRET@github.com:owner/repo")]
    [InlineData("https://user:ghp_SECRET@github.com/owner/repo.git")]
    [InlineData("ssh://ghp_SECRET@github.com/owner/repo")]
    [InlineData("https://user%40x:ghp_SECRET@github.com/owner/repo")]
    public async Task RepositoryUrl_AllUserinfoForms_AreStripped_AndNeverLogged(string url)
    {
        var w = new StringWriter();
        await BuildInfoCommand.RunAsync(Args(_dir).Concat(["--repository-url", url]).ToArray(), w, environment: NoEnv);
        var text = await File.ReadAllTextAsync(Out, TestContext.Current.CancellationToken);
        Assert.DoesNotContain("ghp_SECRET", text);
        Assert.DoesNotContain("ghp_SECRET", w.ToString());
        Assert.Contains("RepositoryUrl = \"https://github.com/owner/repo\"", text);
    }

    [Fact]
    public void ArgsFile_ParsesAwkwardValuesLiterally()
    {
        var content = string.Join("\n",
            "enabled=true",
            "version=1.0.0\"; touch pwned; echo \"",
            "informational-version=a=b=c",
            "namespace=  spaced value  ",
            "class-name=",
            "sdk-version=caf\u00e9 \u2603 \U0001F600",
            "target-framework=it's `x` $(y) %3B ; & | <>",
            "no equals line",
            "=novalue",
            "unknown-key=ignored",
            "output-file=/tmp/out file.g.cs",
            "");
        var o = BuildInfoCommand.ApplyArgsFile(new BuildInfoCommand.Options(), "\uFEFF" + content.Replace("\n", "\r\n"));
        Assert.Equal("1.0.0\"; touch pwned; echo \"", o.Version);
        Assert.Equal("a=b=c", o.InformationalVersion);
        Assert.Equal("  spaced value  ", o.Namespace);
        Assert.Equal("", o.ClassName);
        Assert.Equal("caf\u00e9 \u2603 \U0001F600", o.SdkVersion);
        Assert.Equal("it's `x` $(y) %3B ; & | <>", o.TargetFramework);
        Assert.Equal("/tmp/out file.g.cs", o.OutputFile);
    }

    [Fact]
    public async Task ArgsFile_IsReadFirst_AndCommandLineOverrides()
    {
        var file = Path.Combine(_dir, "args.txt");
        await File.WriteAllTextAsync(file, $"output-file={Out}\nversion=from-file\nsdk-version=1\nnamespace=N\n", TestContext.Current.CancellationToken);
        var code = await BuildInfoCommand.RunAsync(["--args-file", file, "--version", "from-cli", "--enabled", "true", "--project-dir", _dir],
            new StringWriter(), environment: NoEnv);
        Assert.Equal(0, code);
        var text = await File.ReadAllTextAsync(Out, TestContext.Current.CancellationToken);
        Assert.Contains("Version = \"from-cli\"", text);
        Assert.Contains("SdkVersion = \"1\"", text);
    }

    [Fact]
    public async Task MissingArgsFile_ExitsNonZero()
    {
        var w = new StringWriter();
        Assert.Equal(1, await BuildInfoCommand.RunAsync(["--args-file", Path.Combine(_dir, "nope.txt")], w, environment: NoEnv));
    }
}
