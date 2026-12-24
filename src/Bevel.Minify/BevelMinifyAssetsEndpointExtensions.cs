using Bevel.Minify;
using Bevel.Minify.Internal;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Bevel;

/// <summary>Maps whole folders of CSS/JS/HTML as minified static endpoints.</summary>
public static class BevelMinifyAssetsEndpointExtensions
{
    private static readonly string[] DefaultPatterns = ["**/*.css", "**/*.js", "**/*.mjs", "**/*.html", "**/*.htm"];

    /// <summary>Maps files under <paramref name="source" /> matching <paramref name="patterns" /> (default: css, js, mjs, html, htm).</summary>
    public static BevelMinifiedAssetsBuilder MapMinifiedAssets(this IEndpointRouteBuilder endpoints, string source,
        string requestPath, params string[] patterns) =>
        MapMinifiedAssets(endpoints, new BevelAssetFolder(source, requestPath,
            patterns is { Length: > 0 } ? patterns : DefaultPatterns));

    /// <summary>Maps files under <paramref name="source" /> with per-file options.</summary>
    public static BevelMinifiedAssetsBuilder MapMinifiedAssets(this IEndpointRouteBuilder endpoints, string source,
        string requestPath, Action<BevelMinifyFileOptions>? configure, params string[] patterns) =>
        MapMinifiedAssets(endpoints, new BevelAssetFolder(source, requestPath,
            patterns is { Length: > 0 } ? patterns : DefaultPatterns), configure);

    /// <summary>Maps each matched file of <paramref name="folder" /> as its own literal minified route.</summary>
    /// <exception cref="BevelMinifyException">BEVEL147 for a matched file with an unsupported extension; BEVEL146 on self-overwrite.</exception>
    public static BevelMinifiedAssetsBuilder MapMinifiedAssets(this IEndpointRouteBuilder endpoints,
        BevelAssetFolder folder, Action<BevelMinifyFileOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        ArgumentNullException.ThrowIfNull(folder);
        var sp = endpoints.ServiceProvider;
        var env = sp.GetRequiredService<IHostEnvironment>();
        var logger = sp.GetService<ILoggerFactory>()?.CreateLogger("Bevel.Minify");

        var temp = new BevelOptions();
        temp.AssetFolders.Add(folder);
        var resolved = BevelAssetFolders.Resolve(temp, Path.GetFullPath(env.ContentRootPath), [])[0];
        sp.GetService<BevelDevWatchRegistry>()?.Register(resolved.Source, resolved.RequestPath, folder.Patterns);

        var builders = new List<RouteHandlerBuilder>();
        var routes = new List<string>();
        foreach (var (full, relative) in resolved.Files(p =>
                     logger?.LogWarning("Skipping symbolic link '{Path}' in minified assets.", p)))
        {
            if (!MinifyFormats.TryDetect(relative, out var format, out _))
                throw new BevelMinifyException(Diagnostics.UnsupportedExtension,
                    $"'{relative}' matched pattern(s) [{string.Join(", ", folder.Patterns)}] but has an unsupported extension. Supported: .css, .js, .mjs, .html, .htm.");
            var route = (resolved.RequestPath.Length == 0 ? "" : resolved.RequestPath) + "/" + relative;
            builders.Add(MinifiedRouteMapper.Map(endpoints, route, format, [full], configure));
            routes.Add(route);
        }

        if (builders.Count == 0)
            logger?.LogWarning("MapMinifiedAssets matched no files in '{Source}' for patterns [{Patterns}].",
                resolved.Source, string.Join(", ", folder.Patterns));
        return new BevelMinifiedAssetsBuilder(builders, routes);
    }
}
