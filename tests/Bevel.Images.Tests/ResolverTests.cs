using Bevel.Images.Internal;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;

namespace Bevel.Images.Tests;

public sealed class ResolverTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "bevel-img-" + Guid.NewGuid().ToString("N"));
    private readonly string _web;
    private readonly string _assets;

    public ResolverTests()
    {
        _web = Path.Combine(_root, "wwwroot");
        _assets = Path.Combine(_root, "content", "img");
        Directory.CreateDirectory(Path.Combine(_web, "pics"));
        Directory.CreateDirectory(Path.Combine(_assets, "sub"));
        File.WriteAllText(Path.Combine(_web, "pics", "a b.png"), "x");
        File.WriteAllText(Path.Combine(_assets, "sub", "photo.jpg"), "x");
        File.WriteAllText(Path.Combine(_assets, "notes.md"), "x");
        File.WriteAllText(Path.Combine(_root, "secret.png"), "x");
        File.WriteAllText(Path.Combine(_web, "pics", "c#d.png"), "x");
        File.WriteAllText(Path.Combine(_assets, "sub", "q?.jpg"), "x");
    }

    public void Dispose() => Directory.Delete(_root, true);

    private ImageSourceResolver Create(string pathBase = "")
    {
        var options = new BevelOptions { PathBase = pathBase };
        options.AssetFolders.Add(new BevelAssetFolder(_assets, "/media", "*.jpg", "*.png"));
        return new ImageSourceResolver(Options.Create(options), new Env(_root, _web));
    }

    [Fact]
    public void AssetFolderSource()
    {
        var r = Create().Resolve("/media/sub/photo.jpg?v=1#frag");
        Assert.Equal(Path.Combine(_assets, "sub", "photo.jpg"), r.PhysicalPath);
        Assert.Equal("/media/sub/photo.jpg", r.SitePath);
    }

    [Fact]
    public void WwwrootSourceDecodesSegments()
    {
        var r = Create().Resolve("/pics/a%20b.png");
        Assert.Equal(Path.Combine(_web, "pics", "a b.png"), r.PhysicalPath);
    }

    [Fact]
    public void PathBaseIsStripped()
    {
        var r = Create("/repo").Resolve("/repo/media/sub/photo.jpg");
        Assert.Equal("/media/sub/photo.jpg", r.SitePath);
        Assert.Equal("/pics/a%20b.png", Create("/repo").Resolve("/pics/a%20b.png").SitePath);
    }

    [Fact]
    public void EncodedHashInFileNameStaysEncoded()
    {
        var r = Create().Resolve("/pics/c%23d.png");
        Assert.Equal(Path.Combine(_web, "pics", "c#d.png"), r.PhysicalPath);
        Assert.Equal("/pics/c%23d.png", r.SitePath);
        Assert.Equal("/pics/c#d.png", r.DecodedPath);
        // A raw '#' is a fragment delimiter: it is stripped, so this asks for /pics/c, which does not exist.
        Assert.False(Create().TryResolve("/pics/c#d.png").Success);
        var v = VariantPathBuilder.Build(r.DecodedPath, 480, "abcdef0123");
        Assert.Equal("pics/c#d.480w.abcdef01.webp", v);
        Assert.Equal("/pics/c%23d.480w.abcdef01.webp", VariantPathBuilder.ToUrl(v));
    }

    [Fact]
    public void EncodedQuestionMarkInFileNameStaysEncoded()
    {
        var r = Create().Resolve("/media/sub/q%3F.jpg?v=2");
        Assert.Equal(Path.Combine(_assets, "sub", "q?.jpg"), r.PhysicalPath);
        Assert.Equal("/media/sub/q%3F.jpg", r.SitePath);
        var v = VariantPathBuilder.Build(r.DecodedPath, 960, "abcdef0123");
        Assert.Equal("/media/sub/q%3F.960w.abcdef01.webp", VariantPathBuilder.ToUrl(v));
        Assert.Equal("/a%20b%25.480w.x.webp", VariantPathBuilder.ToUrl("a b%.480w.x.webp"));
    }

    [Fact]
    public void PatternsGovernAssetFolders()
    {
        var res = Create().TryResolve("/media/notes.md");
        Assert.False(res.Success);
        Assert.Contains("BEVEL131", res.Error);
    }

    [Theory]
    [InlineData("https://example.com/a.png")]
    [InlineData("//cdn.example.com/a.png")]
    [InlineData("data:image/png;base64,AAAA")]
    [InlineData("/media/missing.jpg")]
    [InlineData("/media/../../secret.png")]
    [InlineData("/media/%2e%2e/%2e%2e/secret.png")]
    [InlineData("/pics/..%2f..%2fsecret.png")]
    [InlineData("/pics/..%5c..%5csecret.png")]
    [InlineData("relative.png")]
    [InlineData("")]
    public void UnresolvableRaisesBevel131(string src)
    {
        var ex = Assert.Throws<ImageDiagnosticException>(() => Create().Resolve(src));
        Assert.Equal("BEVEL131", ex.Code);
        Assert.Contains("Help: https://khalidabuhakmeh.github.io/bevel/reference/diagnostics/bevel131/", ex.Message);
    }

    [Fact]
    public void LinkedFileBelowSourceIsRefused()
    {
        if (OperatingSystem.IsWindows()) return;
        File.CreateSymbolicLink(Path.Combine(_assets, "link.jpg"), Path.Combine(_root, "secret.png"));
        Assert.False(Create().TryResolve("/media/link.jpg").Success);
    }

    [Fact]
    public void LinkedDirectoryBelowSourceIsRefused()
    {
        if (OperatingSystem.IsWindows()) return;
        var outside = Path.Combine(_root, "outside");
        Directory.CreateDirectory(outside);
        File.WriteAllText(Path.Combine(outside, "o.jpg"), "x");
        Directory.CreateSymbolicLink(Path.Combine(_assets, "dir"), outside);
        Assert.False(Create().TryResolve("/media/dir/o.jpg").Success);
    }

    [Fact]
    public void SourceRootMayBeSymlink()
    {
        if (OperatingSystem.IsWindows()) return;
        var link = Path.Combine(_root, "rootlink");
        Directory.CreateSymbolicLink(link, _assets);
        var options = new BevelOptions();
        options.AssetFolders.Add(new BevelAssetFolder(link, "/l", "*.jpg"));
        var resolver = new ImageSourceResolver(Options.Create(options), new Env(_root, _web));
        Assert.True(resolver.TryResolve("/l/sub/photo.jpg").Success);
    }

    [Fact]
    public void WwwrootLinkBelowRootIsRefused()
    {
        if (OperatingSystem.IsWindows()) return;
        File.CreateSymbolicLink(Path.Combine(_web, "pics", "l.png"), Path.Combine(_root, "secret.png"));
        Assert.False(Create().TryResolve("/pics/l.png").Success);
    }

    [Fact]
    public void WwwrootRootMayBeSymlink()
    {
        if (OperatingSystem.IsWindows()) return;
        var link = Path.Combine(_root, "weblink");
        Directory.CreateSymbolicLink(link, _web);
        var resolver = new ImageSourceResolver(Options.Create(new BevelOptions()), new Env(_root, link));
        Assert.True(resolver.TryResolve("/pics/a%20b.png").Success);
    }

    [Fact]
    public void VariantPathIsNextToSourceAndKeepsCase()
    {
        const string key = "ABCDEF0123456789";
        Assert.Equal("media/sub/Photo.480w.abcdef01.webp", VariantPathBuilder.Build("/media/sub/Photo.jpg", 480, key));
        Assert.Equal("a.960w.abcdef01.webp", VariantPathBuilder.Build("/a.png", 960, key));
        Assert.Throws<ArgumentException>(() => VariantPathBuilder.Build("/a/../b.png", 480, key));
        Assert.Throws<ArgumentException>(() => VariantPathBuilder.Build("/a.png", 480, "xyz"));
    }

    private sealed class Env : IWebHostEnvironment
    {
        public Env(string contentRoot, string webRoot)
        {
            ContentRootPath = contentRoot;
            WebRootPath = webRoot;
            WebRootFileProvider = new PhysicalFileProvider(webRoot);
            ContentRootFileProvider = new PhysicalFileProvider(contentRoot);
        }

        public string ApplicationName { get; set; } = "t";
        public IFileProvider WebRootFileProvider { get; set; }
        public string WebRootPath { get; set; }
        public string EnvironmentName { get; set; } = "Development";
        public string ContentRootPath { get; set; }
        public IFileProvider ContentRootFileProvider { get; set; }
    }
}
