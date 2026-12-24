using System.Diagnostics;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis;
using Xunit;

namespace Bevel.Tests.BuildInfo;

/// <summary>
///     Builds a tiny fixture project that imports the in-repo Bevel props/targets, against a hermetic git repository,
///     and checks the generated <c>BevelBuildInfo.g.cs</c> and MSBuild incrementality. Skipped without git.
///     Split across several classes (one shared base) purely so xUnit runs them in parallel: every test here spawns
///     real <c>dotnet build</c> processes, and tests inside one class run serially.
/// </summary>
public abstract class BuildInfoMsBuildTestBase : IDisposable
{
    protected readonly string _root = Path.Combine(Path.GetTempPath(), $"bevel-bi-msbuild-{Guid.NewGuid():N}");
    protected string _projName = "Fx";
    protected string Proj => Path.Combine(_root, _projName);
    protected string Generated => Path.Combine(Proj, "obj", "Debug", "net10.0", "Bevel", "BevelBuildInfo.g.cs");

    public void Dispose()
    {
        if (Environment.GetEnvironmentVariable("BEVEL_KEEP") is null) try { Directory.Delete(_root, true); } catch { /* best effort */ }
    }

    protected static readonly Lazy<bool> GitOk = new(() =>
    {
        try { return Run("git", ["--version"], Path.GetTempPath()).Exit == 0; }
        catch { return false; }
    });

    protected static string RepoRoot()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !Directory.Exists(Path.Combine(d.FullName, "src", "Bevel.Prebuild"))) d = d.Parent;
        return d?.FullName ?? throw new InvalidOperationException("Repo root not found.");
    }

    protected static (int Exit, string Output) Run(string file, IEnumerable<string> args, string dir,
        IDictionary<string, string>? extraEnv = null)
    {
        var psi = new ProcessStartInfo(file)
        {
            WorkingDirectory = dir,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        // Hermetic: no user/system git config, fixed identity and dates, and no CI variables leaking in.
        foreach (var (k, v) in new Dictionary<string, string>
                 {
                     ["GIT_CONFIG_GLOBAL"] = "/dev/null", ["GIT_CONFIG_SYSTEM"] = "/dev/null",
                     ["GIT_AUTHOR_NAME"] = "Test Author", ["GIT_AUTHOR_EMAIL"] = "a@example.com",
                     ["GIT_COMMITTER_NAME"] = "Test Author", ["GIT_COMMITTER_EMAIL"] = "a@example.com",
                     ["GIT_AUTHOR_DATE"] = "2024-05-06T07:08:09+02:00", ["GIT_COMMITTER_DATE"] = "2024-05-06T07:08:09+02:00",
                     ["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1", ["DOTNET_NOLOGO"] = "1", ["MSBUILDDISABLENODEREUSE"] = "1",
                     ["DOTNET_CLI_USE_MSBUILD_SERVER"] = "0"
                 })
            psi.Environment[k] = v;
        foreach (var name in new[]
                 {
                     "CI", "GITHUB_ACTIONS", "TF_BUILD", "GITLAB_CI", "SourceRevisionId"
                 })
            psi.Environment.Remove(name);
        if (extraEnv is not null) foreach (var (k, v) in extraEnv) psi.Environment[k] = v;

        using var p = Process.Start(psi)!;
        var o = p.StandardOutput.ReadToEndAsync();
        var e = p.StandardError.ReadToEndAsync();
        p.WaitForExit();
        return (p.ExitCode, o.Result + e.Result);
    }

    protected string Git(params string[] args)
    {
        var r = Run("git", args, Proj);
        Assert.True(r.Exit == 0, $"git {string.Join(' ', args)} failed: {r.Output}");
        return r.Output.Trim();
    }

    protected void CreateProject(bool initGit, bool tag = true, string extraProperties = "")
    {
        var root = RepoRoot();
        var cfg = AppContext.BaseDirectory.Contains($"{Path.DirectorySeparatorChar}Release{Path.DirectorySeparatorChar}")
            ? "Release"
            : "Debug";
        var tool = Path.Combine(root, "src", "Bevel.Prebuild", "bin", cfg, "net10.0", "Bevel.Prebuild.dll");
        // The in-repo fallback in Bevel.targets uses the fixture's own $(Configuration) (Debug), but CI builds only Release:
        // point at the task assembly built with the same configuration as this test run.
        var tasks = Path.Combine(root, "src", "Bevel.BuildTasks", "bin", cfg, "netstandard2.0", "Bevel.BuildTasks.dll");
        var bevelDll = typeof(BevelBuildInfo).Assembly.Location;
        Directory.CreateDirectory(Path.Combine(Proj, "Data"));
        File.WriteAllText(Path.Combine(Proj, "Fx.csproj"), $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>net10.0</TargetFramework>
                <Nullable>enable</Nullable>
                <ImplicitUsings>enable</ImplicitUsings>
                <RootNamespace>Fx</RootNamespace>
                {extraProperties}
                <BevelPrebuildAssembly>{tool}</BevelPrebuildAssembly>
                <BevelBuildTasksAssembly>{tasks}</BevelBuildTasksAssembly>
              </PropertyGroup>
              <ItemGroup>
                <FrameworkReference Include="Microsoft.AspNetCore.App" />
                <Reference Include="Bevel"><HintPath>{bevelDll}</HintPath></Reference>
              </ItemGroup>
              <Import Project="{Path.Combine(root, "src", "Bevel", "buildTransitive", "Bevel.props")}" />
              <Import Project="{Path.Combine(root, "src", "Bevel", "buildTransitive", "Bevel.targets")}" />
            </Project>
            """);
        File.WriteAllText(Path.Combine(Proj, "Data", "Post.cs"),
            "namespace Fx;\n[DataSource(\"Posts\", \"./posts.json\")]\npublic sealed record Post(string Title);\n");
        File.WriteAllText(Path.Combine(Proj, "Data", "posts.json"), "[{\"title\":\"A\"},{\"title\":\"B\"}]");
        File.WriteAllText(Path.Combine(Proj, "notes.txt"), "one\n");
        File.WriteAllText(Path.Combine(Proj, ".gitignore"), "bin/\nobj/\n");

        if (!initGit) return;
        Git("init", "-q", "-b", "main");
        Git("add", ".");
        Git("-c", "commit.gpgsign=false", "commit", "-q", "-m", "initial");
        if (tag) Git("tag", "v0.1.0");
    }

    protected (int Exit, string Log) Build(params string[] extra) => BuildWithEnv(null, extra);

    protected (int Exit, string Log) BuildWithEnv(IDictionary<string, string>? env, params string[] extra)
    {
        var r = Run("dotnet", ["build", "-v:n", "-nologo", "-clp:NoSummary", .. extra], Proj, env);
        return (r.Exit, r.Output);
    }

    protected string BuildOk(params string[] extra)
    {
        var (exit, log) = Build(extra);
        Assert.True(exit == 0, log);
        return log;
    }

    protected static List<string> Literals(string source) =>
        CSharpSyntaxTree.ParseText(source).GetRoot().DescendantNodes().OfType<LiteralExpressionSyntax>()
            .Where(l => l.Kind() == Microsoft.CodeAnalysis.CSharp.SyntaxKind.StringLiteralExpression)
            .Select(l => l.Token.ValueText).ToList();

    protected static void SkipIfNoGit() => Assert.SkipUnless(GitOk.Value, "git is not available");

    protected bool PwnedAnywhere() => Directory.Exists(_root) &&
        Directory.GetFileSystemEntries(_root, "PWN*", SearchOption.AllDirectories).Length > 0;

    protected void HostileProjectPathCase(string dirName)
    {
        // The project directory (hence obj/, the arguments files and the tool's own paths) is attacker-controlled text.
        _projName = dirName;
        CreateProject(false);
        BuildOk();
        Assert.False(PwnedAnywhere(), "an injected command ran");
        Assert.Contains("Enabled = true", File.ReadAllText(Generated));
        Assert.True(File.Exists(Path.Combine(Proj, "obj", "Debug", "net10.0", "Bevel", "BevelData.g.cs")));
        // Incremental behaviour is unchanged for these paths.
        Assert.Contains("Skipping target \"BevelPrebuild\"", BuildOk());
    }

    protected static TheoryData<string> HostileNames(int part)
    {
        var all = new List<string>
        {
            "with space", "semi;colon", "amp&er and | pipe", "dollar$(touch PWN)", "back`touch PWN`tick", "ünï-日本語-é",
            "sq'uote", "at@sign#hash!bang", "([{braces}])"
        };
        if (!OperatingSystem.IsWindows()) all.Add("q\"; touch PWN; \"");
        var names = new TheoryData<string>();
        for (var i = part; i < all.Count; i += 3) names.Add(all[i]);
        return names;
    }
}


public sealed class BuildInfoMsBuildTests : BuildInfoMsBuildTestBase
{
    [Fact]
    public void TaggedRepo_Deterministic_Regenerates_OnCommitAndDirtyToggle()
    {
        SkipIfNoGit();
        CreateProject(true);
        var hash = Git("rev-parse", "HEAD");

        BuildOk();
        var text = File.ReadAllText(Generated);
        Assert.Contains($"Hash = \"{hash}\"", text);
        Assert.Contains("Tag = \"v0.1.0\"", text);
        Assert.Contains("CommitsSinceTag = 0", text);
        Assert.Contains("IsDirty = false", text);
        Assert.Contains("Branch = \"main\"", text);
        Assert.Contains("Enabled = true", text);
        Assert.Contains("TargetFramework = \"net10.0\"", text);
        Assert.Contains("ContentCounts", text);

        // Determinism: nothing changed -> identical bytes, same mtime, CoreCompile skipped.
        var bytes = File.ReadAllBytes(Generated);
        var past = DateTime.UtcNow.AddHours(-1);
        File.SetLastWriteTimeUtc(Generated, past);
        var log2 = BuildOk();
        Assert.Equal(bytes, File.ReadAllBytes(Generated));
        Assert.Equal(past, File.GetLastWriteTimeUtc(Generated));
        Assert.Contains("Skipping target \"CoreCompile\"", log2);
        Assert.Contains("Skipping target \"BevelPrebuild\"", log2);

        // New commit -> new hash, recompiles.
        File.WriteAllText(Path.Combine(Proj, "notes.txt"), "two\n");
        Git("add", ".");
        Git("-c", "commit.gpgsign=false", "commit", "-q", "-m", "second", "--date=2024-06-01T00:00:00+00:00");
        var hash2 = Git("rev-parse", "HEAD");
        var log3 = BuildOk();
        var text3 = File.ReadAllText(Generated);
        Assert.Contains($"Hash = \"{hash2}\"", text3);
        Assert.Contains("CommitsSinceTag = 1", text3);
        Assert.DoesNotContain("Skipping target \"CoreCompile\"", log3);

        // Dirty toggle.
        File.WriteAllText(Path.Combine(Proj, "notes.txt"), "three\n");
        var log4 = BuildOk();
        Assert.Contains("IsDirty = true", File.ReadAllText(Generated));
        Assert.DoesNotContain("Skipping target \"CoreCompile\"", log4);

        File.WriteAllText(Path.Combine(Proj, "notes.txt"), "two\n");
        BuildOk();
        Assert.Contains("IsDirty = false", File.ReadAllText(Generated));
    }

    [Fact]
    public void RemoteCredentials_AreStripped_FromFileAndLog()
    {
        SkipIfNoGit();
        CreateProject(true);
        Git("remote", "add", "origin", "https://u:s3cr3tTOKEN@github.com/o/r.git");

        var log = BuildOk();
        var text = File.ReadAllText(Generated);
        Assert.Contains("RepositoryUrl = \"https://github.com/o/r\"", text);
        Assert.DoesNotContain("s3cr3tTOKEN", text);
        Assert.DoesNotContain("s3cr3tTOKEN", log);
    }

    [Fact]
    public void MaliciousSubjectAndAuthor_RoundTripExactly()
    {
        SkipIfNoGit();
        CreateProject(false);
        Git("init", "-q", "-b", "main");
        Git("add", ".");
        const string subject = "\"); throw null; // \"\"\" {x} \\";
        const string author = "Evil \"Q\" */ } class X { //";
        var r = Run("git", ["-c", "commit.gpgsign=false", "commit", "-q", "-m", subject], Proj,
            new Dictionary<string, string> { ["GIT_AUTHOR_NAME"] = author, ["GIT_COMMITTER_NAME"] = author });
        Assert.Equal(0, r.Exit);

        BuildOk();
        var literals = Literals(File.ReadAllText(Generated));
        Assert.Contains(subject, literals);
        Assert.Contains(author, literals);
    }

    [Fact]
    public void NonGitDirectory_Builds_WithNullGitFields()
    {
        CreateProject(false);
        BuildOk();
        var text = File.ReadAllText(Generated);
        Assert.Contains("Enabled = true", text);
        Assert.Contains("Hash = null", text);
        Assert.Contains("CommitDate = null", text);
    }

    [Fact]
    public void BuildInfoFalse_CompilesNoFile_AndSpawnsNoGit_AndAllowsDatasetNamedBuild()
    {
        SkipIfNoGit();
        Assert.SkipWhen(OperatingSystem.IsWindows(), "uses a POSIX shell script as a fake git");
        CreateProject(true);
        // A dataset named Build is legal when the feature is off.
        File.WriteAllText(Path.Combine(Proj, "Data", "Post.cs"),
            "namespace Fx;\n[DataSource(\"Build\", \"./posts.json\")]\npublic sealed record Post(string Title);\n");

        var fake = Path.Combine(_root, "fakebin");
        Directory.CreateDirectory(fake);
        var marker = Path.Combine(_root, "git-was-run");
        var script = Path.Combine(fake, "git");
        File.WriteAllText(script, $"#!/bin/sh\ntouch \"{marker}\"\nexit 1\n");
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(script, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var env = new Dictionary<string, string>
            { ["PATH"] = fake + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH") };

        var r = Run("dotnet", ["build", "-v:n", "-nologo", "-p:BevelBuildInfo=false"], Proj, env);
        Assert.True(r.Exit == 0, r.Output);
        Assert.False(File.Exists(Generated));
        Assert.False(File.Exists(marker), "git must not run when build info is off");
        var data = File.ReadAllText(Path.Combine(Proj, "obj", "Debug", "net10.0", "Bevel", "BevelData.g.cs"));
        Assert.Contains("Build { get; }", data);
        Assert.DoesNotContain("IBevelBuildInfoSource", data);

        // Turned on, the same dataset is BEVEL125.
        var clash = Run("dotnet", ["build", "-nologo", "-p:BevelBuildInfo=true"], Proj, env);
        Assert.NotEqual(0, clash.Exit);
        Assert.Contains("BEVEL125", clash.Output);

        // Sanity: the fake git is picked up when on, and a failing git never breaks the build.
        File.WriteAllText(Path.Combine(Proj, "Data", "Post.cs"),
            "namespace Fx;\n[DataSource(\"Posts\", \"./posts.json\")]\npublic sealed record Post(string Title);\n");
        var on = Run("dotnet", ["build", "-nologo", "-p:BevelBuildInfo=true"], Proj, env);
        Assert.True(on.Exit == 0, on.Output);
        Assert.True(File.Exists(marker));
        Assert.Contains("Hash = null", File.ReadAllText(Generated));
    }

    [Fact]
    public void TurningBuildInfoOff_DeletesStaleFile()
    {
        SkipIfNoGit();
        CreateProject(true);
        BuildOk();
        Assert.True(File.Exists(Generated));
        BuildOk("-p:BevelBuildInfo=false");
        Assert.False(File.Exists(Generated));
    }

    [Fact]
    public void WatchBuild_ReusesExistingBuildInfo_WithoutSpawningGit_UnlessOptedIn()
    {
        SkipIfNoGit();
        Assert.SkipWhen(OperatingSystem.IsWindows(), "uses a POSIX shell script as a fake git");
        CreateProject(true);
        BuildOk();
        Assert.True(File.Exists(Generated));
        var initial = File.ReadAllBytes(Generated);

        var fake = Path.Combine(_root, "fakebin-watch");
        Directory.CreateDirectory(fake);
        var marker = Path.Combine(_root, "git-was-run-watch");
        var script = Path.Combine(fake, "git");
        File.WriteAllText(script, $"#!/bin/sh\ntouch \"{marker}\"\nexit 1\n");
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(script, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var env = new Dictionary<string, string>
        {
            ["PATH"] = fake + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH"),
            ["DOTNET_WATCH"] = "1"
        };

        var skipped = Run("dotnet", ["build", "-nologo"], Proj, env);
        Assert.True(skipped.Exit == 0, skipped.Output);
        Assert.Equal(initial, File.ReadAllBytes(Generated));
        Assert.False(File.Exists(marker), "git must not run during dotnet watch when BevelBuildInfo.g.cs already exists");

        var optIn = Run("dotnet", ["build", "-nologo", "-p:BevelBuildInfoInWatch=true"], Proj, env);
        Assert.True(optIn.Exit == 0, optIn.Output);
        Assert.True(File.Exists(marker), "git must run when BevelBuildInfoInWatch=true");
    }

}

public sealed class BuildInfoMsBuildInjectionTests : BuildInfoMsBuildTestBase
{
    [Fact]
    public void ShellMetacharactersInProperties_AreInert_AndRoundTrip()
    {
        CreateProject(false);
        const string evil = "1.0.0\"; touch pwned; echo \"";
        const string win = "2.0 & echo pwned & rem \" | calc";
        // The MSBuild command line strips quotes from -p: values, so the payloads arrive as environment variables
        // (which MSBuild exposes as properties). InformationalVersion is not parsed by NuGet restore.
        string Informational(string value)
        {
            var (exit, log) = BuildWithEnv(new Dictionary<string, string> { ["InformationalVersion"] = value });
            Assert.True(exit == 0, log);
            return value;
        }

        Informational(evil);
        var first = Literals(File.ReadAllText(Generated));
        Informational(win);
        Assert.Empty(Directory.GetFiles(_root, "pwned*", SearchOption.AllDirectories));
        var literals = Literals(File.ReadAllText(Generated));
        Assert.Contains(evil, first);
        Assert.Contains(win, literals);
    }

    [Fact]
    public void RepositoryUrlWithScpStyleCredentials_NeverAppearsInLogOrFile()
    {
        SkipIfNoGit();
        CreateProject(true); // no git remote
        var log = BuildOk("-v:diag", "-p:RepositoryUrl=ghp_SECRET@github.com:owner/repo");
        var text = File.ReadAllText(Generated);
        Assert.DoesNotContain("ghp_SECRET", text);
        Assert.Contains("RepositoryUrl = \"https://github.com/owner/repo\"", text);

        // MSBuild itself echoes properties given with -p: at diag verbosity. Everything Bevel logs (the tool command line and
        // output) must stay clean: the value reaches the tool only through the arguments file.
        var bevelLines = log.Split('\n').Where(l => l.Contains("build-info", StringComparison.Ordinal)
                                                  && !l.Contains("RepositoryUrl=", StringComparison.Ordinal)
                                                  && !l.Contains("RepositoryUrl =", StringComparison.Ordinal));
        Assert.DoesNotContain(bevelLines, l => l.Contains("ghp_SECRET", StringComparison.Ordinal));
        Assert.Contains("--args-file", log);
    }

    [Fact]
    public void ToolFailure_ReplacesAnOlderFile_WithTheDisabledFallback_AndTheBuildStillSucceeds()
    {
        SkipIfNoGit();
        Assert.SkipWhen(OperatingSystem.IsWindows(), "uses the POSIX 'false' command as a failing tool");
        CreateProject(true);
        BuildOk();
        Assert.Contains("Enabled = true", File.ReadAllText(Generated));

        // Same git state, but the tool now fails: the earlier real file must not be compiled as current.
        var log = BuildOk("-p:_BevelBuildInfoCommand=false");
        var text = File.ReadAllText(Generated);
        Assert.Contains("Enabled = false", text);
        Assert.DoesNotContain("Hash", text);
        Assert.Contains("tool failed", log);

        // Recovery: the next normal build restores the real file.
        BuildOk();
        Assert.Contains("Enabled = true", File.ReadAllText(Generated));
    }

    [Fact]
    public void ShellMetacharactersInPrebuildProperties_NeverRunACommand()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "POSIX shell payloads");
        // Namespace and constants that would break out of a quoted command line. The values are not valid C#, so the build may
        // fail, but only with ordinary compiler / BEVEL diagnostics: never through a shell, never running the payload.
        CreateProject(false, extraProperties: """
            <DefineConstants>$(DefineConstants);MY_SYMBOL;$(PWN_DUMMY)</DefineConstants>
            """);
        // Environment variables become MSBuild properties verbatim (the -p: command line would strip quotes).
        var (exit, log) = BuildWithEnv(new Dictionary<string, string> { ["UserSecretsId"] = "id\"; touch PWN; \"$(touch PWN)`touch PWN`" });
        Assert.True(exit == 0, log);
        Assert.False(PwnedAnywhere(), "an injected command ran");

        var args = File.ReadAllText(Path.Combine(Proj, "obj", "Debug", "net10.0", "Bevel", "bevel-prebuild-args.txt"));
        Assert.Contains("user-secrets-id=id\"; touch PWN; \"$(touch PWN)`touch PWN`", args);
        Assert.Contains("define-constants=", args);
        Assert.Contains("MY_SYMBOL", args);
    }

    [Fact]
    public void HostileRootNamespace_FailsWithNormalDiagnostics_NotAShell()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "POSIX shell payloads");
        CreateProject(false, extraProperties: "");
        var csproj = Path.Combine(Proj, "Fx.csproj");
        File.WriteAllText(csproj, File.ReadAllText(csproj).Replace("<RootNamespace>Fx</RootNamespace>",
            "<RootNamespace>Fx\"; touch PWN; \"$(echo x)</RootNamespace>"));
        var (_, log) = Build();
        Assert.False(PwnedAnywhere(), "an injected command ran");
        Assert.DoesNotContain("/bin/sh", log);
        Assert.DoesNotContain("MSB3073", log);
    }

    [Fact]
    public void PrebuildFailure_StillSurfacesBevelDiagnostics_WithCodes_AndFailsTheBuild()
    {
        CreateProject(false);
        // A source file that does not parse as the declared format: any BEVEL error must keep its code and fail the build.
        File.WriteAllText(Path.Combine(Proj, "Data", "Post.cs"),
            "namespace Fx;\n[DataSource(\"Posts\", \"./missing.json\")]\npublic sealed record Post(string Title);\nthis is not C#\n");
        var (exit, log) = Build();
        Assert.NotEqual(0, exit);
        Assert.DoesNotContain("MSB3073", log);
        Assert.Matches(@"error [A-Z]+\d+", log);
    }

    [Fact]
    public void ProjectWithoutDatasets_Builds_AndEmitsNoBuildInfo()
    {
        // No generated site data means nothing to attach Build to: the file must be absent and not compiled.
        CreateProject(false);
        File.Delete(Path.Combine(Proj, "Data", "Post.cs"));
        File.Delete(Path.Combine(Proj, "Data", "posts.json"));
        BuildOk();
        Assert.False(File.Exists(Generated));
    }
}

public sealed class BuildInfoMsBuildHostilePathTests1 : BuildInfoMsBuildTestBase
{
    public static TheoryData<string> HostileDirectoryNames() => HostileNames(0);

    [Theory]
    [MemberData(nameof(HostileDirectoryNames))]
    public void ShellMetacharactersInProjectPath_NeverRunACommand_AndBuildInfoIsStillGenerated(string dirName) =>
        HostileProjectPathCase(dirName);
}

public sealed class BuildInfoMsBuildHostilePathTests2 : BuildInfoMsBuildTestBase
{
    public static TheoryData<string> HostileDirectoryNames() => HostileNames(1);

    [Theory]
    [MemberData(nameof(HostileDirectoryNames))]
    public void ShellMetacharactersInProjectPath_NeverRunACommand_AndBuildInfoIsStillGenerated(string dirName) =>
        HostileProjectPathCase(dirName);
}

public sealed class BuildInfoMsBuildHostilePathTests3 : BuildInfoMsBuildTestBase
{
    public static TheoryData<string> HostileDirectoryNames() => HostileNames(2);

    [Theory]
    [MemberData(nameof(HostileDirectoryNames))]
    public void ShellMetacharactersInProjectPath_NeverRunACommand_AndBuildInfoIsStillGenerated(string dirName) =>
        HostileProjectPathCase(dirName);
}

public sealed class BuildInfoMsBuildPublishExportTests : BuildInfoMsBuildTestBase
{
    [Theory]
    [InlineData("q\"; touch PWN; \"")]
    [InlineData("dollar$(touch PWN)")]
    [InlineData("back`touch PWN`tick")]
    [InlineData("semi;colon & amp")]
    public void PublishExport_WithHostilePaths_RunsNoShell_AndExports(string dirName)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "POSIX shell payloads (and '\"' is illegal in Windows paths)");
        _projName = dirName;
        CreateProject(false);
        // A stand-in app: records its arguments the way the real export mode receives them.
        var csproj = Path.Combine(Proj, "Fx.csproj");
        File.WriteAllText(csproj, File.ReadAllText(csproj).Replace("<TargetFramework>", "<OutputType>Exe</OutputType><TargetFramework>"));
        File.WriteAllText(Path.Combine(Proj, "Program.cs"), """
            if (args.Length == 2 && args[0] == "--bevel-build")
            {
                Directory.CreateDirectory(args[1]);
                File.WriteAllText(Path.Combine(args[1], "exported.txt"), args[1] + "|" + Environment.GetEnvironmentVariable("DOTNET_gcServer"));
            }
            """);
        var pub = Path.Combine(_root, "pub out");
        var r = Run("dotnet", ["publish", "-c", "Debug", "-nologo", "-p:BevelExportOnPublish=true", "-o", pub], Proj);
        Assert.True(r.Exit == 0, r.Output);
        Assert.False(PwnedAnywhere(), "an injected command ran");
        var exported = File.ReadAllText(Path.Combine(pub, "wwwroot", "exported.txt"));
        Assert.Equal(Path.Combine(pub, "wwwroot") + Path.DirectorySeparatorChar + "|0", exported);
    }
}
