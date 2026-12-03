using System.Reflection;
using Bevel;
using Bevel.SocialCards;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

// Renders every generated config (Generated/<id>/Config.cs) with the real engine through a static export.
//   BuilderFixtures <generatedDir> <outDir>
// Per config id: <outDir>/<id>.png, <outDir>/<id>.log (every log line, "level|category|message") and <outDir>/<id>.error on failure.
var generated = Path.GetFullPath(args[0]);
var outDir = Path.GetFullPath(args[1]);
Directory.CreateDirectory(outDir);

var failed = 0;
foreach (var type in Assembly.GetExecutingAssembly().GetTypes().Where(t => typeof(IFixtureConfig).IsAssignableFrom(t) && t is { IsClass: true, IsAbstract: false }).OrderBy(t => t.FullName, StringComparer.Ordinal))
{
    var config = (IFixtureConfig)Activator.CreateInstance(type)!;
    var logs = new LogSink();
    try
    {
        var root = Path.Combine(generated, config.Id);
        var export = Path.Combine(outDir, config.Id + ".site");
        if (Directory.Exists(export)) Directory.Delete(export, true);

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = root, WebRootPath = Path.Combine(root, "wwwroot") });
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();
        builder.Logging.SetMinimumLevel(LogLevel.Debug);
        builder.Logging.AddProvider(logs);
        builder.Services.AddBevel(o =>
        {
            o.ExportOnStart = false;
            o.OutputPath = export;
        });
        config.Configure(builder);
        await using var app = builder.Build();
        config.Map(app);
        await app.ExportStaticSiteAsync(cancellationToken: CancellationToken.None);

        File.Copy(Path.Combine(export, "cards", "home.png"), Path.Combine(outDir, config.Id + ".png"), true);
        Directory.Delete(export, true);
    }
    catch (Exception ex)
    {
        failed++;
        File.WriteAllText(Path.Combine(outDir, config.Id + ".error"), ex.ToString());
    }

    File.WriteAllLines(Path.Combine(outDir, config.Id + ".log"), logs.Lines);
}

return failed == 0 ? 0 : 1;

/// <summary>One generated configuration: the builder's Program.cs and mapping snippets, compiled verbatim.</summary>
public interface IFixtureConfig
{
    string Id { get; }

    /// <summary>Contains the emitted <c>builder.Services.AddBevelSocialCards(...)</c> statement.</summary>
    void Configure(WebApplicationBuilder builder);

    /// <summary>Contains the emitted <c>app.MapSocialCard(...)</c> / <c>app.MapSocialCards&lt;Post&gt;(...)</c> statement.</summary>
    void Map(WebApplication app);
}

/// <summary>The collection item type the emitted <c>MapSocialCards&lt;Post&gt;</c> snippet refers to ("adjust Post and IPosts to your own types").</summary>
public sealed record Post(string Slug, string Title, string? Description, DateTimeOffset? Date, string[] Tags)
{
    public SocialCardData? Card { get; init; }
}

public interface IPosts
{
    IReadOnlyList<Post> Items { get; }
}

public sealed class Posts(IReadOnlyList<Post> items) : IPosts
{
    public IReadOnlyList<Post> Items { get; } = items;
}

internal sealed class LogSink : ILoggerProvider
{
    private readonly List<string> _lines = [];

    public IReadOnlyList<string> Lines
    {
        get
        {
            lock (_lines) return _lines.ToArray();
        }
    }

    public ILogger CreateLogger(string categoryName) => new SinkLogger(categoryName, this);

    public void Dispose()
    {
    }

    private sealed class SinkLogger(string category, LogSink sink) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            var text = formatter(state, exception).ReplaceLineEndings(" ");
            lock (sink._lines) sink._lines.Add($"{logLevel}|{category}|{text}");
        }
    }
}
