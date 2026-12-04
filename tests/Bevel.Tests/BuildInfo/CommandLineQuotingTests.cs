using System.Text;
using Bevel.BuildTasks;
using Xunit;

namespace Bevel.Tests.BuildInfo;

public sealed class CommandLineQuotingTests
{
    /// <summary>Reference parser: the documented CommandLineToArgvW / MSVCRT rules (2n backslashes + quote, 2n+1 backslashes + quote).</summary>
    private static List<string> ParseWindowsCommandLine(string line)
    {
        var result = new List<string>();
        var i = 0;
        while (true)
        {
            while (i < line.Length && (line[i] == ' ' || line[i] == '\t')) i++;
            if (i >= line.Length) return result;
            var sb = new StringBuilder();
            var inQuotes = false;
            while (i < line.Length && (inQuotes || (line[i] != ' ' && line[i] != '\t')))
            {
                var backslashes = 0;
                while (i < line.Length && line[i] == '\\') { backslashes++; i++; }
                if (i < line.Length && line[i] == '"')
                {
                    sb.Append('\\', backslashes / 2);
                    if (backslashes % 2 == 1) sb.Append('"');
                    else inQuotes = !inQuotes;
                    i++;
                }
                else
                {
                    sb.Append('\\', backslashes);
                    if (i < line.Length && (inQuotes || (line[i] != ' ' && line[i] != '\t'))) { sb.Append(line[i]); i++; }
                }
            }

            result.Add(sb.ToString());
        }
    }

    public static TheoryData<string> Samples() =>
    [
        "", " ", "plain", "with space", "tab\there", "quote\"inside", "\"", "\"\"", "\\", "\\\\", "trail\\", "trail space\\",
        "trail space\\\\", "a\\\"b", "a\\\\\"b", "C:\\Program Files\\dotnet\\", "C:\\x y\\\\", "\"; touch pwned; \"", "$(x) `y` & | > < ^ %PATH%",
        "ünï cödé 日本語", "--flag=va lue", "new\nline", "\\\"", "\\ \\"
    ];

    [Theory]
    [MemberData(nameof(Samples))]
    public void SingleArgument_RoundTrips(string arg) =>
        Assert.Equal([arg], ParseWindowsCommandLine(CommandLineQuoting.Quote(arg)));

    [Fact]
    public void ManyArguments_RoundTrip_InOrder()
    {
        var all = Samples().Select(d => d.Data).ToArray();
        Assert.Equal(all, ParseWindowsCommandLine(CommandLineQuoting.Join(all)));
    }

    [Fact]
    public void Randomized_RoundTrips()
    {
        var rng = new Random(1234);
        const string alphabet = "ab \t\\\"\\\"'$;&|`%é";
        for (var n = 0; n < 2000; n++)
        {
            var args = Enumerable.Range(0, rng.Next(1, 5))
                .Select(_ => new string(Enumerable.Range(0, rng.Next(0, 10)).Select(_ => alphabet[rng.Next(alphabet.Length)]).ToArray()))
                .ToArray();
            Assert.Equal(args, ParseWindowsCommandLine(CommandLineQuoting.Join(args)));
        }
    }

    private static readonly string Root = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "r"));

    [Fact]
    public void DotnetHost_PrefersHostPath_ThenRoot_ThenAbsolutePathEntries_AndIgnoresRelativeOnes()
    {
        var sep = Path.PathSeparator;
        var host = Path.Combine(Root, "host", "dotnet");
        var env = new Dictionary<string, string?> { ["DOTNET_HOST_PATH"] = host };
        Assert.Equal(host, DotnetHost.Resolve(k => env.GetValueOrDefault(k), p => p == host, false));

        var exeRoot = Path.Combine(Root, "dr", "dotnet");
        env = new() { ["DOTNET_HOST_PATH"] = host, ["DOTNET_ROOT"] = Path.Combine(Root, "dr") };
        Assert.Equal(exeRoot, DotnetHost.Resolve(k => env.GetValueOrDefault(k), p => p == exeRoot, false));

        // A 'dotnet' in the working directory (relative or empty PATH entries) must never be chosen.
        var good = Path.Combine(Root, "bin", "dotnet");
        env = new() { ["PATH"] = string.Join(sep, "", ".", "rel", Path.Combine(Root, "bin")) };
        var checkedPaths = new List<string>();
        Assert.Equal(good, DotnetHost.Resolve(k => env.GetValueOrDefault(k), p => { checkedPaths.Add(p); return p == good; }, false));
        Assert.All(checkedPaths, p => Assert.True(Path.IsPathRooted(p)));
    }

    [Fact]
    public void DotnetHost_RelativeHostPathOrRoot_AreRejected()
    {
        var env = new Dictionary<string, string?> { ["DOTNET_HOST_PATH"] = "dotnet", ["DOTNET_ROOT"] = "rel" };
        var seen = new List<string>();
        Assert.Null(DotnetHost.Resolve(k => env.GetValueOrDefault(k), p => { seen.Add(p); return !Path.IsPathRooted(p); }, false));
        Assert.All(seen, p => Assert.True(Path.IsPathRooted(p)));
    }

    [Fact]
    public void DotnetHost_FailsClosed_WhenNothingIsFound_NeverReturnsABareName()
    {
        var env = new Dictionary<string, string?> { ["PATH"] = Path.Combine(Root, "bin"), ["HOME"] = Path.Combine(Root, "home") };
        Assert.Null(DotnetHost.Resolve(k => env.GetValueOrDefault(k), _ => false, false));
        Assert.Null(DotnetHost.Resolve(k => env.GetValueOrDefault(k), _ => false, true));
    }

    [Fact]
    public void DotnetHost_FallsBackToWellKnownLocations()
    {
        var env = new Dictionary<string, string?> { ["HOME"] = Path.Combine(Root, "home"), ["ProgramFiles"] = Path.Combine(Root, "pf") };
        var unix = Path.Combine(Root, "home", ".dotnet", "dotnet");
        Assert.Equal(unix, DotnetHost.Resolve(k => env.GetValueOrDefault(k), p => p == unix, false));
        var win = Path.Combine(Root, "pf", "dotnet", "dotnet.exe");
        Assert.Equal(win, DotnetHost.Resolve(k => env.GetValueOrDefault(k), p => p == win, true));
    }

    [Theory]
    [InlineData(true, true, ProcessTreeKiller.Strategy.KillTree)]
    [InlineData(true, false, ProcessTreeKiller.Strategy.KillTree)]
    [InlineData(false, true, ProcessTreeKiller.Strategy.TaskKill)]
    [InlineData(false, false, ProcessTreeKiller.Strategy.KillSingle)]
    public void ProcessTreeKiller_PicksTheTreeAwareStrategyFirst(bool hasTree, bool windows, ProcessTreeKiller.Strategy expected) =>
        Assert.Equal(expected, ProcessTreeKiller.Choose(hasTree, windows));

    [Fact]
    public void ProcessTreeKiller_KillsGrandchildren()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "uses sh");
        var psi = new System.Diagnostics.ProcessStartInfo("/bin/sh")
            { UseShellExecute = false, RedirectStandardOutput = true };
        psi.ArgumentList.Add("-c");
        psi.ArgumentList.Add("sleep 300 & echo $!; wait");
        using var p = System.Diagnostics.Process.Start(psi)!;
        var childPid = int.Parse(p.StandardOutput.ReadLine()!);
        ProcessTreeKiller.Kill(p);
        Assert.True(p.WaitForExit(10_000));
        var gone = false;
        for (var i = 0; i < 50 && !gone; i++)
        {
            try { System.Diagnostics.Process.GetProcessById(childPid).Refresh(); Thread.Sleep(100); }
            catch (ArgumentException) { gone = true; }
        }

        Assert.True(gone, "grandchild survived Cancel");
    }
}
