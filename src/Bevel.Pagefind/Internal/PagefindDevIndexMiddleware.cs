using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bevel.Pagefind.Internal;

/// <summary>
///     Adds the dev index middleware as the outermost step. It runs before the application's own pipeline (so before
///     <c>UsePathBase</c>), therefore the prefix is matched against <c>PathBase + Path</c> using Bevel's configured
///     <c>BevelOptions.PathBase</c>, and also against a <c>Path</c> that a preceding <c>UsePathBase</c> already stripped.
/// </summary>
internal sealed class PagefindDevIndexStartupFilter : IStartupFilter
{
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        var env = app.ApplicationServices.GetRequiredService<IHostEnvironment>();
        var o = app.ApplicationServices.GetRequiredService<IOptions<BevelPagefindOptions>>().Value;
        if (o.Enabled && o.ServeDevIndex && env.IsDevelopment() && !PagefindDevIndexMiddleware.IsExportMode(app.ApplicationServices))
            app.UseMiddleware<PagefindDevIndexMiddleware>();
        next(app);
    };
}

internal sealed class PagefindDevIndexMiddleware
{
    private static readonly Dictionary<string, string> ContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".js"] = "text/javascript",
        [".css"] = "text/css",
        [".json"] = "application/json",
        [".pf_meta"] = "application/octet-stream",
        [".pf_index"] = "application/octet-stream",
        [".pf_fragment"] = "application/octet-stream",
        [".pagefind"] = "application/octet-stream",
        [".wasm"] = "application/wasm",
    };

    private readonly RequestDelegate _next;
    private readonly ILogger _logger;
    private readonly string? _root;
    private readonly string _relativeDir;
    private readonly string _prefix; // "/pagefind/"
    private readonly string _bevelBase; // "" or "/repo"
    private int _logged;

    public PagefindDevIndexMiddleware(RequestDelegate next, IOptions<BevelPagefindOptions> options, IOptions<BevelOptions> bevel,
        IHostEnvironment env, ILogger<PagefindDevIndexMiddleware> logger)
    {
        _next = next;
        _logger = logger;
        _relativeDir = options.Value.DevIndexDirectory;
        _root = PagefindDevIndexPaths.Resolve(env.ContentRootPath, _relativeDir);
        _prefix = "/" + options.Value.OutputSubdirectory.Trim('/') + "/";
        _bevelBase = (bevel.Value.PathBase ?? "").TrimEnd('/');
    }

    /// <summary>
    ///     Export mode: Bevel core's detector is internal, so this mirrors it (<c>ExportOnStart</c> option, else
    ///     <c>--bevel-build</c> / <c>BEVEL_BUILD</c>).
    /// </summary>
    internal static bool IsExportMode(IServiceProvider sp)
    {
        var configured = sp.GetService<IOptions<BevelOptions>>()?.Value.ExportOnStart;
        if (configured is not null) return configured.Value;
        foreach (var arg in Environment.GetCommandLineArgs().Skip(1))
            if (string.Equals(arg, "--bevel-build", StringComparison.OrdinalIgnoreCase) || arg.StartsWith("--bevel-build=", StringComparison.OrdinalIgnoreCase))
                return true;
        var env = Environment.GetEnvironmentVariable("BEVEL_BUILD");
        return string.Equals(env, "true", StringComparison.OrdinalIgnoreCase) || env == "1";
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var request = context.Request;
        var relative = MatchPrefix(request);
        if (relative is null)
        {
            await _next(context);
            return;
        }

        if (!HttpMethods.IsGet(request.Method) && !HttpMethods.IsHead(request.Method))
        {
            await _next(context);
            return;
        }

        var file = Resolve(relative);
        if (file is null || !ContentTypes.TryGetValue(Path.GetExtension(file), out var contentType))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        LogStaleOnce();
        var length = new FileInfo(file).Length;
        context.Response.StatusCode = StatusCodes.Status200OK;
        context.Response.ContentType = contentType;
        context.Response.ContentLength = length;
        context.Response.Headers.CacheControl = "no-cache";
        if (HttpMethods.IsHead(request.Method)) return;
        await context.Response.SendFileAsync(file, context.RequestAborted);
    }

    /// <summary>The raw (still encoded) remainder after <c>{base}/{subdir}/</c>, or null when the request is not under the prefix.</summary>
    private string? MatchPrefix(HttpRequest request)
    {
        // Path (and PathBase) are decoded by ASP.NET Core; RawTarget-style double decoding is avoided: we decode exactly once, here.
        var path = request.Path.Value ?? "";
        if (_bevelBase.Length == 0)
            return path.StartsWith(_prefix, StringComparison.Ordinal) ? path[_prefix.Length..] : null;

        // Configured PathBase: whole-segment {PathBase}/{sub}/ on PathBase+Path, or the already-stripped form only when
        // the request's PathBase is exactly the configured one (UsePathBase applied).
        var reqBase = request.PathBase.Value ?? "";
        if (string.Equals(reqBase, _bevelBase, StringComparison.OrdinalIgnoreCase))
            return path.StartsWith(_prefix, StringComparison.Ordinal) ? path[_prefix.Length..] : null;
        var full = reqBase + path;
        var expected = _bevelBase + _prefix;
        if (full.StartsWith(expected, StringComparison.OrdinalIgnoreCase)) return full[expected.Length..];
        return null;
    }

    private string? Resolve(string relative)
    {
        if (_root is null || relative.Length == 0 || relative.EndsWith('/')) return null;
        if (relative.Contains('\\') || relative.Contains('\0') || relative.StartsWith('/')) return null;
        var segments = relative.Split('/');
        if (segments.Any(static s => s.Length == 0 || s == ".." || s == "." || Path.IsPathRooted(s))) return null;

        var rootWithSep = _root + Path.DirectorySeparatorChar;
        var full = Path.GetFullPath(Path.Combine(_root, Path.Combine(segments)));
        if (!full.StartsWith(rootWithSep, PagefindDevIndexPaths.PathComparison)) return null;

        // Neither the root, nor any directory down to the file, nor the file may be a link.
        if (!Directory.Exists(_root) || PagefindDevIndexPaths.IsLink(new DirectoryInfo(_root))) return null;
        var current = _root;
        for (var i = 0; i < segments.Length - 1; i++)
        {
            current = Path.Combine(current, segments[i]);
            var d = new DirectoryInfo(current);
            if (!d.Exists || PagefindDevIndexPaths.IsLink(d)) return null;
        }

        var f = new FileInfo(full);
        return f.Exists && !PagefindDevIndexPaths.IsLink(f) ? full : null;
    }

    private void LogStaleOnce()
    {
        if (Interlocked.Exchange(ref _logged, 1) != 0) return;
        var builtAt = "at an unknown time";
        try
        {
            var meta = PagefindDevIndexPaths.MetadataPath(_root!);
            if (File.Exists(meta))
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(meta));
                if (doc.RootElement.TryGetProperty("builtAt", out var b) && b.GetString() is { } s) builtAt = s;
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { }

        _logger.LogInformation(Diagnostics.EventFor(Diagnostics.StaleDevIndex), "{Message}", Diagnostics.FormatAs("info", Diagnostics.StaleDevIndex,
            $"Serving stale Pagefind index built {builtAt} from {_relativeDir}; rebuild with `dotnet run -- --bevel-build --bevel-out obj/bevel/site-preview`."));
    }
}
