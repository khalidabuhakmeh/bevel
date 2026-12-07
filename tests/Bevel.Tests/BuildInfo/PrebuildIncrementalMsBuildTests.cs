using Xunit;

namespace Bevel.Tests.BuildInfo;

/// <summary>
///     Builds the fixture project with real <c>dotnet build</c> processes and checks how <c>BevelPrebuild</c> and
///     <c>CoreCompile</c> behave for loaders that must refetch (<c>BevelPrebuildAlwaysRun</c>) and in design-time builds.
/// </summary>
public sealed class PrebuildIncrementalMsBuildTests : BuildInfoMsBuildTestBase
{
    private string DataFile => Path.Combine(Proj, "obj", "Debug", "net10.0", "Bevel", "BevelData.g.cs");

    private static bool Ran(string log, string target) => log.Contains($"Building target \"{target}\" completely");

    private static bool Skipped(string log, string target) => log.Contains($"Skipping target \"{target}\"");

    [Fact]
    public void AlwaysRun_UnchangedContent_RunsPrebuildEveryBuild_ButSkipsCoreCompile()
    {
        CreateProject(false, extraProperties: "<BevelPrebuildAlwaysRun>true</BevelPrebuildAlwaysRun>");
        BuildOk("-v:d");
        var stamp = File.GetLastWriteTimeUtc(DataFile);
        var bytes = File.ReadAllBytes(DataFile);

        var second = BuildOk("-v:d");
        Assert.True(Ran(second, "BevelPrebuild"), second);
        Assert.True(Skipped(second, "CoreCompile"), second);
        Assert.Equal(stamp, File.GetLastWriteTimeUtc(DataFile));
        Assert.Equal(bytes, File.ReadAllBytes(DataFile));

        var third = BuildOk("-v:d");
        Assert.True(Ran(third, "BevelPrebuild"), third);
        Assert.True(Skipped(third, "CoreCompile"), third);

        // Timings are not compiled: they sit next to the app instead.
        Assert.DoesNotContain("LoadTime", File.ReadAllText(Path.Combine(Proj, "obj", "Debug", "net10.0", "Bevel", "BevelStats.g.cs")));
        Assert.True(File.Exists(Path.Combine(Proj, "bin", "Debug", "net10.0", "Fx.bevel-timings.json")));
    }

    [Fact]
    public void AlwaysRun_ChangedContent_Recompiles()
    {
        CreateProject(false, extraProperties: "<BevelPrebuildAlwaysRun>true</BevelPrebuildAlwaysRun>");
        BuildOk("-v:d");
        File.WriteAllText(Path.Combine(Proj, "Data", "posts.json"), "[{\"title\":\"A\"},{\"title\":\"C\"}]");

        var log = BuildOk("-v:d");
        Assert.True(Ran(log, "BevelPrebuild"), log);
        Assert.True(Ran(log, "CoreCompile"), log);
    }

    [Fact]
    public void Default_UnchangedContent_SkipsPrebuildAndCoreCompile_AndRerunsOnChange()
    {
        CreateProject(false);
        BuildOk("-v:d");

        var second = BuildOk("-v:d");
        Assert.True(Skipped(second, "BevelPrebuild"), second);
        Assert.True(Skipped(second, "CoreCompile"), second);

        File.WriteAllText(Path.Combine(Proj, "Data", "posts.json"), "[{\"title\":\"A\"}]");
        var third = BuildOk("-v:d");
        Assert.True(Ran(third, "BevelPrebuild"), third);
        Assert.True(Ran(third, "CoreCompile"), third);
    }

    [Fact]
    public void DesignTimeBuild_DoesNotRunPrebuild_ButStillCompilesGeneratedFiles()
    {
        CreateProject(false, extraProperties: "<BevelPrebuildAlwaysRun>true</BevelPrebuildAlwaysRun>");
        BuildOk();
        var stamp = File.GetLastWriteTimeUtc(DataFile);
        string[] design =
            ["-p:DesignTimeBuild=true", "-p:SkipCompilerExecution=true", "-p:ProvideCommandLineArgs=true"];

        var (exit, log) = Build(["-v:d", "-t:Compile", .. design]);
        Assert.True(exit == 0, log);
        Assert.False(Ran(log, "BevelPrebuild"), log);
        Assert.Equal(stamp, File.GetLastWriteTimeUtc(DataFile));

        var items = Run("dotnet", ["msbuild", "-nologo", "-t:Compile", "-getItem:Compile", .. design], Proj);
        Assert.True(items.Exit == 0, items.Output);
        Assert.Contains("BevelData.g.cs", items.Output);
        Assert.Contains("BevelStats.g.cs", items.Output);
    }

    [Theory]
    [InlineData("BevelData.g.cs")]
    [InlineData("BevelStats.g.cs")]
    public void DeletedGeneratedFile_WithCurrentStamp_RunsPrebuildAndRestoresIt(string file)
    {
        CreateProject(false);
        BuildOk();
        var path = Path.Combine(Path.GetDirectoryName(DataFile)!, file);
        Assert.True(File.Exists(Path.Combine(Path.GetDirectoryName(DataFile)!, "bevel-prebuild.stamp")));
        File.Delete(path);

        var log = BuildOk("-v:d");
        Assert.True(Ran(log, "BevelPrebuild"), log);
        Assert.True(File.Exists(path));
        Assert.True(File.Exists(DataFile));
    }

    [Fact]
    public void Publish_IncludesTimingsSidecar()
    {
        CreateProject(false);
        var pub = Path.Combine(_root, "pub");
        var r = Run("dotnet", ["publish", "-nologo", "-o", pub], Proj);
        Assert.True(r.Exit == 0, r.Output);
        Assert.True(File.Exists(Path.Combine(pub, "Fx.bevel-timings.json")), r.Output);
    }
}
