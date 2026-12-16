using Bevel.Minify;
using Bevel.Minify.Internal;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;

namespace Bevel;

/// <summary>Maps source files (or bundles) as minified static endpoints.</summary>
public static class BevelMinifyEndpointExtensions
{
    /// <summary>Maps one file at a literal route; the format is detected from <paramref name="sourcePath" />.</summary>
    /// <exception cref="BevelMinifyException">BEVEL147 for an unsupported extension; BEVEL146 when the route would overwrite its source on export.</exception>
    public static RouteHandlerBuilder MapMinifiedFile(this IEndpointRouteBuilder endpoints, string route,
        string sourcePath, Action<BevelMinifyFileOptions>? configure = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        return MinifiedRouteMapper.Map(endpoints, route, BevelMinifyResults.Detect(sourcePath), [sourcePath], configure);
    }

    /// <summary>Maps one CSS file.</summary>
    public static RouteHandlerBuilder MapMinifiedCss(this IEndpointRouteBuilder endpoints, string route,
        string sourcePath, Action<BevelMinifyFileOptions>? configure = null) =>
        MapMinifiedCss(endpoints, route, [sourcePath], configure);

    /// <summary>Maps an ordered CSS bundle.</summary>
    public static RouteHandlerBuilder MapMinifiedCss(this IEndpointRouteBuilder endpoints, string route,
        IEnumerable<string> sourcePaths, Action<BevelMinifyFileOptions>? configure = null) =>
        MapExplicit(endpoints, route, BevelMinifyFormat.Css, sourcePaths, configure);

    /// <summary>Maps one JavaScript file.</summary>
    public static RouteHandlerBuilder MapMinifiedJs(this IEndpointRouteBuilder endpoints, string route,
        string sourcePath, Action<BevelMinifyFileOptions>? configure = null) =>
        MapMinifiedJs(endpoints, route, [sourcePath], configure);

    /// <summary>Maps an ordered JavaScript bundle.</summary>
    public static RouteHandlerBuilder MapMinifiedJs(this IEndpointRouteBuilder endpoints, string route,
        IEnumerable<string> sourcePaths, Action<BevelMinifyFileOptions>? configure = null) =>
        MapExplicit(endpoints, route, BevelMinifyFormat.JavaScript, sourcePaths, configure);

    private static RouteHandlerBuilder MapExplicit(IEndpointRouteBuilder endpoints, string route,
        BevelMinifyFormat format, IEnumerable<string> sourcePaths, Action<BevelMinifyFileOptions>? configure)
    {
        ArgumentNullException.ThrowIfNull(sourcePaths);
        var list = sourcePaths.ToList();
        foreach (var p in list)
            if (!MinifyFormats.TryDetect(p, out var f, out _) || f != format)
                throw new BevelMinifyException(Diagnostics.UnsupportedExtension,
                    $"'{p}' is not a {(format == BevelMinifyFormat.Css ? ".css" : ".js/.mjs")} file.");
        return MinifiedRouteMapper.Map(endpoints, route, format, list, configure);
    }
}
