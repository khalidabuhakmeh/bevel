using Bevel.Prebuild;
using Xunit;

namespace Bevel.Tests;

/// <summary>
///     Bevel.Markdown processors through the real prebuild (compile Data/, ALC load, DI construct, process).
///     Project reference only: nupkg asset resolution is covered by eng/smoke-test.sh.
/// </summary>
public sealed class MarkdownPackagePrebuildTests : IDisposable
{
    private const string Models = """
                                  using Bevel.Markdown;
                                  namespace Md;
                                  [DataSource("Posts", "Content/posts")]
                                  public sealed record Post(
                                      string Slug,
                                      string RawMarkdown,
                                      [Process<WordCountProcessor>(nameof(RawMarkdown))] int WordCount,
                                      [Process<ExcerptProcessor>(nameof(RawMarkdown))] string Excerpt,
                                      [Process<HeadingsProcessor>(nameof(RawMarkdown))] IReadOnlyList<MarkdownHeading> Headings,
                                      [Process<ShoutProcessor>(nameof(RawMarkdown))] string Shout);
                                  """;

    private const string Custom = """
                                  using Bevel.Markdown;
                                  namespace Md;
                                  public sealed class ShoutProcessor(IBevelMarkdown markdown) : IProcessor<string, string>
                                  {
                                      public string Process(string source) => "H1:" + markdown.Headings(source)[0].Id;
                                  }
                                  """;

    private const string Registered = """
                                      using Microsoft.Extensions.Configuration;
                                      using Microsoft.Extensions.DependencyInjection;
                                      using Bevel.Markdown;
                                      namespace Md;
                                      public sealed class Startup : IBevelDataStartup
                                      {
                                          public void ConfigureServices(IServiceCollection s, IConfiguration c) => s.AddBevelMarkdown();
                                      }
                                      """;

    private const string Unregistered = """
                                        using Microsoft.Extensions.Configuration;
                                        using Microsoft.Extensions.DependencyInjection;
                                        namespace Md;
                                        public sealed class Startup : IBevelDataStartup
                                        {
                                            public void ConfigureServices(IServiceCollection s, IConfiguration c) { }
                                        }
                                        """;

    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"bevel-mdpkg-{Guid.NewGuid():N}");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    private async Task<PrebuildResult> RunAsync(string startup, string custom = Custom)
    {
        Directory.CreateDirectory(Path.Combine(_dir, "Data"));
        Directory.CreateDirectory(Path.Combine(_dir, "Content", "posts"));
        await File.WriteAllTextAsync(Path.Combine(_dir, "Content", "posts", "hello.md"),
            "---\ntitle: Hi\n---\n# Hello World\n\nOne two three four.\n\n<!--more-->\n\n## Second Part!\n\nfive six\n", Ct);
        string[] files = new[] { ("Models.cs", Models), ("Startup.cs", startup), ("Custom.cs", custom) }
            .Select(f =>
            {
                var p = Path.Combine(_dir, "Data", f.Item1);
                File.WriteAllText(p, f.Item2);
                return p;
            }).ToArray();
        // Framework + Bevel + Bevel.Markdown + Markdig, as MSBuild would hand them over.
        var refs = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries).ToList();
        Assert.Contains(refs, r => Path.GetFileName(r) == "Bevel.Markdown.dll");
        Assert.Contains(refs, r => Path.GetFileName(r) == "Markdig.dll");
        return await PrebuildEngine.RunAsync(new PrebuildOptions
        {
            ProjectDirectory = _dir,
            OutputDirectory = Path.Combine(_dir, "obj", "Bevel"),
            RootNamespace = "Md",
            SourceFiles = files,
            ReferencePaths = refs
        }, Ct);
    }

    [Fact]
    public async Task Processors_run_through_prebuild_and_write_values()
    {
        var r = await RunAsync(Registered);
        var code = await SnapshotCompileHarness.ReadGeneratedAsync(r.GeneratedFilePath, Ct);
        // Word count includes headings: Hello World One two three four Second Part five six = 10.
        Assert.Contains("10", code);
        Assert.Contains("hello-world", code); // heading id
        Assert.Contains("second-part", code);
        Assert.Contains("One two three four.", code); // excerpt up to <!--more-->
        Assert.Contains("H1:hello-world", code); // user processor injecting IBevelMarkdown directly
    }

    [Fact]
    public async Task Missing_AddBevelMarkdown_fails_with_BEVELMD001_wrapped_in_BEVEL086()
    {
        var ex = await Assert.ThrowsAsync<BevelDataGraphException>(() => RunAsync(Unregistered));
        Assert.All(ex.Diagnostics, d => Assert.Equal("BEVEL086", d.Id));
        var url = "https://khalidabuhakmeh.github.io/bevel/reference/diagnostics/bevelmd001/";
        var md = ex.Diagnostics.Where(d => d.Message.Contains("BEVELMD001")).ToList();
        Assert.Equal(3, md.Count); // WordCount, Excerpt, Headings
        foreach (var d in md)
        {
            Assert.Contains("AddBevelMarkdown", d.Message);
            Assert.Equal(1, Count(d.ToString(), "Help:")); // BEVEL086 doesn't append a second link
            Assert.Contains("Help: " + url, d.ToString());
        }

        // The user processor injecting IBevelMarkdown directly gets the generic missing-service BEVEL086.
        Assert.Contains(ex.Diagnostics, d => d.Message.Contains("Md.ShoutProcessor") && d.Message.Contains("IBevelMarkdown"));
    }

    private static int Count(string s, string needle)
    {
        int n = 0, i = 0;
        while ((i = s.IndexOf(needle, i, StringComparison.Ordinal)) >= 0) { n++; i += needle.Length; }
        return n;
    }
}
