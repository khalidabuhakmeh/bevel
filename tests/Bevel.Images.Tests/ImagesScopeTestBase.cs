using Bevel.Images.Internal;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging;

namespace Bevel.Images.Tests;

/// <summary>A temp site (wwwroot/pics, wwwroot/sub/pics) and a service provider with Bevel.Images, shared by the scope, PathBase, width-limit and probe tests.</summary>
public abstract class ImagesScopeTestBase : IDisposable
{
    protected static readonly CancellationToken Ct = TestContext.Current.CancellationToken;
    protected readonly string _root = Path.Combine(Path.GetTempPath(), "bevel-r2-" + Guid.NewGuid().ToString("N"));
    protected readonly string _web;
    protected readonly List<string> _log = [];

    protected ImagesScopeTestBase()
    {
        _web = Path.Combine(_root, "wwwroot");
        Directory.CreateDirectory(Path.Combine(_web, "pics"));
        Directory.CreateDirectory(Path.Combine(_web, "sub", "pics"));
        var fixtures = Path.Combine(GoldenImage.RepoRoot, "tests", "Fixtures", "Images");
        File.Copy(Path.Combine(fixtures, "baseline.jpg"), Path.Combine(_web, "pics", "baseline.jpg"));
        File.Copy(Path.Combine(fixtures, "alpha.png"), Path.Combine(_web, "pics", "alpha.png"));
        File.Copy(Path.Combine(fixtures, "baseline.jpg"), Path.Combine(_web, "sub", "pics", "only-in-sub.jpg"));
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    private sealed class Links : ISiteLinks
    {
        public string To(object item) => throw new NotSupportedException();
        public string To<TPage>(object itemOrRouteValues) where TPage : IComponent => throw new NotSupportedException();
        public string To<TPage>() where TPage : IComponent => throw new NotSupportedException();
        public string Asset(string path) => path;
    }

    internal sealed class Env(string root, string web) : IWebHostEnvironment
    {
        public string ApplicationName { get; set; } = "t";
        public IFileProvider WebRootFileProvider { get; set; } = new PhysicalFileProvider(web);
        public string WebRootPath { get; set; } = web;
        public string EnvironmentName { get; set; } = "Development";
        public string ContentRootPath { get; set; } = root;
        public IFileProvider ContentRootFileProvider { get; set; } = new PhysicalFileProvider(root);
    }

    private sealed class ListLogger(List<string> sink) : ILoggerProvider, ILogger
    {
        public ILogger CreateLogger(string c) => this;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel l) => true;
        public void Log<TState>(LogLevel l, EventId e, TState s, Exception? x, Func<TState, Exception?, string> f)
        {
            lock (sink) sink.Add(f(s, x));
        }

        public void Dispose() { }
    }

    protected ServiceProvider Build(string pathBase = "", Action<BevelImagesOptions>? configure = null)
    {
        var s = new ServiceCollection();
        s.AddLogging(b => b.AddProvider(new ListLogger(_log)));
        s.Configure<BevelOptions>(o => o.PathBase = pathBase);
        s.AddSingleton<ISiteLinks>(new Links());
        s.AddSingleton<IWebHostEnvironment>(new Env(_root, _web));
        s.AddSingleton<IHttpContextAccessor, HttpContextAccessor>();
        s.AddBevelImages(configure);
        return s.BuildServiceProvider();
    }

    internal static ResponsiveImagePreparer Prep(IServiceScope scope) => scope.ServiceProvider.GetRequiredService<ResponsiveImagePreparer>();
}
