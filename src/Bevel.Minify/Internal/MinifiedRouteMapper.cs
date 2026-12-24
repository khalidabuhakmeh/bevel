using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bevel.Minify.Internal;

internal static class MinifiedRouteMapper
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder endpoints, string route, BevelMinifyFormat format,
        IReadOnlyList<string> sourcePaths, Action<BevelMinifyFileOptions>? configure)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        var sp = endpoints.ServiceProvider;
        if (sp.GetService<IBevelMinifier>() is null)
            throw new InvalidOperationException(
                "Minified mapping requires Bevel.Minify services. Call services.AddBevelMinify() before mapping minified routes.");
        if (string.IsNullOrWhiteSpace(route) || !route.StartsWith('/') || route.Contains('{') || route.Contains('}'))
            throw new ArgumentException($"Route '{route}' must start with '/' and must not contain route parameters.",
                nameof(route));
        if (sourcePaths.Count == 0) throw new ArgumentException("At least one source path is required.");
        if (format == BevelMinifyFormat.Html && sourcePaths.Count > 1)
            throw new ArgumentException("HTML cannot be bundled; pass a single source path.");

        var env = sp.GetRequiredService<IHostEnvironment>();
        var sources = sourcePaths.Select(p => MinifySource.Resolve(env, p)).ToList();
        GuardSelfOverwrite(sp, route, sources);

        if (MinifyFormats.TryDetect(route, out var routeFormat, out _) && routeFormat != format)
            sp.GetService<ILoggerFactory>()?.CreateLogger("Bevel.Minify").LogWarning(
                "{Message}", Diagnostics.Format("warning", "BEVEL147",
                    $"Route '{route}' has an extension that does not match its source format ({format})."));

        var options = BevelMinifyResults.Configure(configure);
        var identity = "route:" + route;
        return endpoints.MapStatic(route, (HttpContext _) => BevelMinifyResults.Serve(identity, format, sources, options,
                StatusCodes.Status200OK))
            .WithMetadata(new BevelFingerprintAssetMetadata(respectInclude: true));
    }

    private static void GuardSelfOverwrite(IServiceProvider sp, string route, IReadOnlyList<MinifySource> sources)
    {
        var webRoot = sp.GetService<IWebHostEnvironment>()?.WebRootPath;
        if (string.IsNullOrWhiteSpace(webRoot)) return;
        var output = sp.GetService<IOptions<BevelOptions>>()?.Value.OutputPath;
        var env = sp.GetRequiredService<IHostEnvironment>();
        if (!string.IsNullOrWhiteSpace(output) &&
            !BevelOutputSafety.SamePath(Path.GetFullPath(Path.Combine(env.ContentRootPath, output)),
                Path.GetFullPath(webRoot))) return;

        var dest = Path.GetFullPath(Path.Combine(webRoot,
            route.TrimStart('/').Replace('/', Path.DirectorySeparatorChar)));
        foreach (var s in sources)
            if (BevelOutputSafety.SamePath(s.FullPath, dest))
                throw new BevelMinifyException(Diagnostics.SelfOverwrite,
                    $"Route '{route}' would export to '{dest}', overwriting its own source file. Either (1) move the source outside wwwroot (for example 'Styles/site.css'), (2) map to a distinct route (for example '/css/site.min.css'), or (3) set BevelOptions.OutputPath to a separate directory (for example \"dist\").");
    }
}
