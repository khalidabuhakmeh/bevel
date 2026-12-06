using Bevel.Markdown;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging;

namespace Bevel.Images.Tests;

/// <summary>A temp site (wwwroot/pics with fixtures), an export-mode service provider, and a log sink, for the theme and rewrite tests.</summary>
internal sealed class ImageTestHost : IAsyncDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "bevel-imghost-" + Guid.NewGuid().ToString("N"));

    public ImageTestHost(string pathBase = "", Action<BevelImagesOptions>? configure = null, bool withRun = true, bool withImages = true)
    {
        var web = Path.Combine(_root, "wwwroot");
        Directory.CreateDirectory(Path.Combine(web, "pics"));
        var fixtures = Path.Combine(GoldenImage.RepoRoot, "tests", "Fixtures", "Images");
        File.Copy(Path.Combine(fixtures, "baseline.jpg"), Path.Combine(web, "pics", "light.jpg"));
        File.Copy(Path.Combine(fixtures, "alpha.png"), Path.Combine(web, "pics", "dark.png"));
        File.WriteAllText(Path.Combine(web, "pics", "dark.svg"), "<svg width=\"10\" height=\"5\"/>");
        File.WriteAllText(Path.Combine(web, "pics", "light.svg"), "<svg width=\"8\" height=\"6\"/>");

        var s = new ServiceCollection();
        s.AddLogging(b => b.SetMinimumLevel(LogLevel.Debug).AddProvider(new Sink(Log)));
        s.Configure<BevelOptions>(o => { o.PathBase = pathBase; o.ExportOnStart = true; });
        s.AddSingleton<ISiteLinks>(new PrefixLinks(pathBase));
        s.AddSingleton<IWebHostEnvironment>(new Env(_root, web));
        s.AddBevelMarkdown();
        if (withImages) s.AddBevelImages(configure);
        Provider = s.BuildServiceProvider();
        if (withImages) Provider.GetRequiredService<BevelExportState>()
            .Activate(new Dictionary<BevelEndpointRegistration, HashSet<string>>(), run: withRun ? Bevel.Images.Internal.ImageRequirementCollector.DefaultRun : null);
    }

    public ServiceProvider Provider { get; }

    public List<string> Log { get; } = [];

    public IBevelMarkdownRenderer Renderer => Provider.GetRequiredService<IBevelMarkdownRenderer>();

    public IBevelImages Images => Provider.GetRequiredService<IBevelImages>();

    public async ValueTask DisposeAsync()
    {
        await Provider.DisposeAsync();
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    private sealed class PrefixLinks(string prefix) : ISiteLinks
    {
        public string To(object item) => throw new NotSupportedException();
        public string To<TPage>(object itemOrRouteValues) where TPage : IComponent => throw new NotSupportedException();
        public string To<TPage>() where TPage : IComponent => throw new NotSupportedException();
        public string Asset(string path) => path.StartsWith('/') && !path.StartsWith("//") && !(prefix.Length > 0 && path.StartsWith(prefix + "/")) ? prefix + path : path;
    }

    private sealed class Env(string root, string web) : IWebHostEnvironment
    {
        public string ApplicationName { get; set; } = "t";
        public IFileProvider WebRootFileProvider { get; set; } = new PhysicalFileProvider(web);
        public string WebRootPath { get; set; } = web;
        public string EnvironmentName { get; set; } = "Development";
        public string ContentRootPath { get; set; } = root;
        public IFileProvider ContentRootFileProvider { get; set; } = new PhysicalFileProvider(root);
    }

    private sealed class Sink(List<string> sink) : ILoggerProvider, ILogger
    {
        public ILogger CreateLogger(string c) => this;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel l) => true;
        public void Log<TState>(LogLevel l, EventId e, TState s, Exception? x, Func<TState, Exception?, string> f)
        {
            lock (sink) sink.Add($"{l}: {f(s, x)}");
        }

        public void Dispose() { }
    }
}
