using System.Xml;
using System.Xml.Linq;
using Xunit;

namespace Bevel.Tests;

/// <summary>
///     Shipped MSBuild targets run on every machine that builds a Bevel site, with attacker-influenced paths and properties.
///     <c>Exec</c> goes through /bin/sh or cmd.exe, so it is banned: use BevelRunTool. See README.md → "Build-time steps".
/// </summary>
public sealed class BuildTargetsSecurityTests
{
    private static string RepoRoot()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !Directory.Exists(Path.Combine(d.FullName, "src", "Bevel.Prebuild"))) d = d.Parent;
        return d?.FullName ?? throw new InvalidOperationException("Repo root not found.");
    }

    private static IEnumerable<string> ShippedBuildFiles()
    {
        var sep = Path.DirectorySeparatorChar;
        return new[] { "*.targets", "*.props" }
            .SelectMany(p => Directory.EnumerateFiles(Path.Combine(RepoRoot(), "src"), p, SearchOption.AllDirectories))
            .Where(f => !f.Contains($"{sep}bin{sep}") && !f.Contains($"{sep}obj{sep}"));
    }

    [Fact]
    public void Scan_FindsTheShippedBevelTargets()
    {
        // Guards the guard: an empty scan would pass vacuously.
        Assert.Contains(ShippedBuildFiles(), f => f.EndsWith("Bevel.targets", StringComparison.Ordinal));
        Assert.Contains(ShippedBuildFiles(), f => f.EndsWith("Bevel.props", StringComparison.Ordinal));
    }

    [Fact]
    public void NoShippedTargetsOrProps_UseExec()
    {
        var root = RepoRoot();
        var offenders = new List<string>();
        foreach (var file in ShippedBuildFiles())
        {
            var doc = XDocument.Load(file, LoadOptions.SetLineInfo);
            foreach (var e in doc.Descendants().Where(e => e.Name.LocalName == "Exec"))
                offenders.Add($"{Path.GetRelativePath(root, file)}:{(e is IXmlLineInfo li ? li.LineNumber : 0)}");
        }

        Assert.True(offenders.Count == 0,
            "<Exec> runs through a shell and is banned in shipped .targets/.props. Start the process with the BevelRunTool task " +
            "(no shell) instead. See README.md → \"Build-time steps\". Found: " + string.Join(", ", offenders));
    }
}
