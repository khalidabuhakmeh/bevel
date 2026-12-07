using System.Diagnostics;
using Xunit;

namespace Bevel.Tests;

/// <summary>
///     Exports the Conference sample in a child process (the same command the tutorial uses) and checks that the
///     <c>SpeakerCard</c> Markdown component rendered in the closing panel page. One export, shared by the tests.
/// </summary>
public sealed class ConferenceSampleTests : IClassFixture<ConferenceSampleTests.Export>
{
    private readonly Export _export;

    public ConferenceSampleTests(Export export)
    {
        _export = export;
    }

    [Fact]
    public void Export_ExitsZero()
    {
        Assert.True(_export.ExitCode == 0, _export.Output);
    }

    [Fact]
    public void ClosingPanel_RendersASpeakerCardPerPanelist()
    {
        var html = File.ReadAllText(Path.Combine(_export.Dist, "sessions", "closing-panel", "index.html"));
        Assert.Contains("class=\"speaker-card\"", html);
        Assert.Equal(5, System.Text.RegularExpressions.Regex.Matches(html, "class=\"speaker-card\"").Count);
        foreach (var name in new[] { "Ada Okafor", "Mateo Ribeiro", "Priya Raman", "Jonas Lindqvist", "Sam Carter" })
            Assert.Contains(name, html);
        Assert.DoesNotContain("&lt;SpeakerCard", html);
        Assert.DoesNotContain("<SpeakerCard", html);
    }

    public sealed class Export : IDisposable
    {
        public Export()
        {
            Dist = Path.Combine(Path.GetTempPath(), "bevel-conf-" + Guid.NewGuid().ToString("N"));
            var d = new DirectoryInfo(AppContext.BaseDirectory);
            while (d is not null && !Directory.Exists(Path.Combine(d.FullName, "samples", "Bevel.Conference"))) d = d.Parent;
            var root = d?.FullName ?? throw new InvalidOperationException("Repo root not found.");
            var psi = new ProcessStartInfo("dotnet")
            {
                WorkingDirectory = root,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            foreach (var a in new[] { "run", "--project", Path.Combine("samples", "Bevel.Conference"), "-c", "Release", "--", "--bevel-build", Dist })
                psi.ArgumentList.Add(a);
            psi.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
            using var p = Process.Start(psi)!;
            var o = p.StandardOutput.ReadToEndAsync();
            var e = p.StandardError.ReadToEndAsync();
            p.WaitForExit();
            ExitCode = p.ExitCode;
            Output = o.Result + e.Result;
        }

        public string Dist { get; }
        public int ExitCode { get; }
        public string Output { get; }

        public void Dispose()
        {
            try { Directory.Delete(Dist, true); } catch (IOException) { }
        }
    }
}
