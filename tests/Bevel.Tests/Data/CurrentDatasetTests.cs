using Xunit;
using static Bevel.Tests.Data.DataHarness;

namespace Bevel.Tests.Data;

/// <summary><see cref="BevelLoadContext.CurrentDataset" /> and <see cref="BevelLoadContext.ResolveSourcePath" />.</summary>
public sealed class CurrentDatasetTests : IDisposable
{
    private readonly DataHarness _h = new();
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _h.Dispose();
    }

    private const string Models = """
                                  using System.IO;
                                  using System.Linq;
                                  namespace Snap;

                                  public static class Probe
                                  {
                                      public static string Describe(BevelLoadContext c, string sourcePath)
                                      {
                                          var d = c.CurrentDataset!;
                                          var b = Path.GetRelativePath(c.ContentRootPath, d.SourceBase).Replace('\\', '/');
                                          return $"{d.Name}|{d.SourcePath}|{b}|{File.Exists(c.ResolveSourcePath(sourcePath))}";
                                      }
                                  }

                                  [DataSource("Docs", "Content/docs")]
                                  [Process<DocProbe>]
                                  [PostProcess<DocPost>]
                                  public sealed record Doc(string Slug, string SourcePath, string? Seen = null);

                                  public sealed class DocProbe(BevelLoadContext c) : IProcessor<Doc>
                                  {
                                      public ProcessResult<Doc> Process(Doc d) => d with { Seen = Probe.Describe(c, d.SourcePath) };
                                  }

                                  public sealed class DocPost(BevelLoadContext c) : IDatasetProcessor<Doc>
                                  {
                                      public IReadOnlyList<Doc> Process(IReadOnlyList<Doc> items) =>
                                          items.Select(d => d with { Seen = d.Seen + "|post:" + Probe.Describe(c, d.SourcePath) }).ToList();
                                  }

                                  [DataSource("One", "Content/one.md")]
                                  [Process<OneProbe>]
                                  public sealed record One(string Slug, string SourcePath, string? Seen = null);

                                  public sealed class OneProbe(BevelLoadContext c) : IProcessor<One>
                                  {
                                      public ProcessResult<One> Process(One d) => d with { Seen = Probe.Describe(c, d.SourcePath) };
                                  }

                                  [DataSource("Files", "Content/files/**/*.json")]
                                  [Process<FileProbe>]
                                  [PostProcess<FilePost>]
                                  public sealed record FileItem(string Name, string SourcePath, string? Seen = null);

                                  public sealed class FileProbe(BevelLoadContext c) : IProcessor<FileItem>
                                  {
                                      public ProcessResult<FileItem> Process(FileItem d) => d with { Seen = Probe.Describe(c, d.SourcePath) };
                                  }

                                  public sealed class FilePost(BevelLoadContext c) : IDatasetProcessor<FileItem>
                                  {
                                      public IReadOnlyList<FileItem> Process(IReadOnlyList<FileItem> items) =>
                                          items.Select(d => d with { Seen = d.Seen + "|post:" + Probe.Describe(c, d.SourcePath) }).ToList();
                                  }
                                  """;

    [Fact]
    public async Task Processors_AndPostProcessors_SeeTheirDataset_AndResolveRealFiles()
    {
        await _h.WriteAsync("Content/docs/a.md", "---\ntitle: A\n---\nbody\n");
        await _h.WriteAsync("Content/docs/sub/b.md", "---\ntitle: B\n---\nbody\n");
        await _h.WriteAsync("Content/one.md", "---\ntitle: One\n---\nbody\n");
        await _h.WriteAsync("Content/files/x.json", """{"name":"x"}""");
        await _h.WriteAsync("Content/files/deep/y.json", """{"name":"y"}""");

        var data = await _h.LoadAsync(Models);

        var docs = Items(data, "Docs").ToDictionary(d => (string)Get(d, "SourcePath")!, d => (string)Get(d, "Seen")!);
        Assert.Equal("Docs|Content/docs|Content/docs|True|post:Docs|Content/docs|Content/docs|True", docs["a.md"]);
        Assert.Equal("Docs|Content/docs|Content/docs|True|post:Docs|Content/docs|Content/docs|True", docs["sub/b.md"]);

        var one = data.GetType().GetProperty("One")!.GetValue(data)!;
        Assert.Equal("One|Content/one.md|.|True", Get(one, "Seen")); // single file: content root

        var files = Items(data, "Files").ToDictionary(d => (string)Get(d, "SourcePath")!, d => (string)Get(d, "Seen")!);
        const string f = "Files|Content/files/**/*.json|Content/files|True";
        Assert.Equal($"{f}|post:{f}", files["x.json"]);
        Assert.Equal($"{f}|post:{f}", files["deep/y.json"]);
    }

    [Fact]
    public void OutsideALoad_CurrentDatasetIsNull_AndResolveSourcePathUsesContentRoot()
    {
        var ctx = new BevelLoadContext(_h.Site);
        Assert.Null(ctx.CurrentDataset);
        Assert.Equal(Path.Combine(_h.Site, "a", "b.md"), ctx.ResolveSourcePath("a/b.md"));
        Assert.Equal(Path.Combine(_h.Root, "docs", "x.md"), ctx.ResolveSourcePath("@/docs/x.md"));
        var abs = Path.Combine(_h.Root, "abs.md");
        Assert.Equal(abs, ctx.ResolveSourcePath(abs));
    }

    [Fact]
    public async Task LoadAsync_RestoresThePreviousDataset_AfterSuccess_AndAfterFailure()
    {
        await _h.WriteAsync("Content/a.json", """[{"name":"a"}]""");
        await _h.WriteAsync("Content/bad.json", "{ not json");
        var ctx = new BevelLoadContext(_h.Site);
        var outer = new BevelDatasetInfo("Outer", "x", Path.Combine(_h.Site, "outer"));
        ctx.SetCurrentDataset(outer);

        var ok = new BevelDataSourceLoader(typeof(Named), new DataSourceAttribute("A", "Content/a.json"));
        await ok.LoadAsync(ctx, Ct);
        Assert.Same(outer, ctx.CurrentDataset);

        var bad = new BevelDataSourceLoader(typeof(Named), new DataSourceAttribute("Bad", "Content/bad.json"));
        await Assert.ThrowsAnyAsync<Exception>(() => bad.LoadAsync(ctx, Ct));
        Assert.Same(outer, ctx.CurrentDataset);
    }

    public sealed record Named(string Name);
}
