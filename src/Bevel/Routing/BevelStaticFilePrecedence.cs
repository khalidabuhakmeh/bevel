using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Matching;
using Microsoft.AspNetCore.Routing.Template;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Primitives;

namespace Bevel;

/// <summary>
///     Hides files at URLs that Bevel endpoints serve (including the manifest) from the web root file provider, so
///     <c>UseStaticFiles()</c>/<c>UseDefaultFiles()</c> can never serve a stale exported file — regardless of where they
///     sit relative to routing.
/// </summary>
internal sealed class BevelHidingFileProvider(IFileProvider inner, BevelEndpointRegistry registry) : IFileProvider
{
    private (TemplateMatcher Matcher, bool Guarded)[]? _matchers;
    private int _registrations = -1;

    public IFileInfo GetFileInfo(string subpath)
    {
        var path = subpath.StartsWith('/') ? subpath : "/" + subpath;
        return IsHidden(path) ? new NotFoundFileInfo(subpath) : inner.GetFileInfo(subpath);
    }

    public IDirectoryContents GetDirectoryContents(string subpath)
    {
        return inner.GetDirectoryContents(subpath);
    }

    public IChangeToken Watch(string filter)
    {
        return inner.Watch(filter);
    }

    private bool IsHidden(string path)
    {
        if (path[(path.LastIndexOf('/') + 1)..]
            .StartsWith(".bevel-output", StringComparison.OrdinalIgnoreCase)) return true; // manifest and lock file

        var matchers = Matchers();
        var hasFallback = HasFallbackPolicy();
        // A directory-style file (<route>/index.html) is also stale when the route exists without it (e.g. output style changed).
        var candidates = path.EndsWith("/index.html", StringComparison.OrdinalIgnoreCase)
            ? new[] { path, path.Length == "/index.html".Length ? "/" : path[..^"/index.html".Length] }
            : [path];
        // A path whose last segment has a file extension (/css/site.css) is a real static file, not a page, when the
        // route's last segment is a bare parameter ("/{Section}/{Slug}"): page slugs have no extension, so such a
        // template must not shadow wwwroot files. Literal routes ("/rss.xml") and templates with a literal tail
        // ("/{Slug}.html") still hide their files.
        var lastSegment = path[(path.LastIndexOf('/') + 1)..];
        var hasExtension = Path.HasExtension(lastSegment) &&
                           !lastSegment.EndsWith(".html", StringComparison.OrdinalIgnoreCase);
        foreach (var candidate in candidates)
        {
            var pathString = new PathString(candidate);
            foreach (var (matcher, guarded) in matchers)
            {
                if (!matcher.TryMatch(pathString, new RouteValueDictionary())) continue;
                // Only an UNGUARDED bare-parameter page route yields to a real file. A guarded one (authorization,
                // endpoint filters, fallback policy...) keeps hiding it, so a UseStaticFiles() placed before routing
                // cannot serve the file around the guard.
                if (hasExtension && !guarded && !hasFallback && IsBareParameterTail(matcher.Template)) continue;
                return true;
            }
        }

        return false;
    }

    private static bool IsBareParameterTail(Microsoft.AspNetCore.Routing.Template.RouteTemplate template)
    {
        var tail = template.Segments.Count == 0 ? null : template.Segments[^1];
        return tail is { Parts.Count: 1 } && tail.Parts[0].IsParameter;
    }

    private bool HasFallbackPolicy()
    {
        var services = registry.RootRouteBuilder?.ServiceProvider;
        var provider = services?.GetService(typeof(IAuthorizationPolicyProvider)) as IAuthorizationPolicyProvider;
        if (provider is null) return false;
        var task = provider.GetFallbackPolicyAsync();
        return (task.IsCompletedSuccessfully ? task.Result : task.GetAwaiter().GetResult()) is not null;
    }

    private (TemplateMatcher Matcher, bool Guarded)[] Matchers()
    {
        var registrations = registry.Registrations;
        if (_matchers is not null && _registrations == registrations.Count) return _matchers;

        var built = registrations
            .SelectMany(static r => r.EndpointSource?.Invoke() ?? [])
            .OfType<RouteEndpoint>()
            .Where(static e => !string.IsNullOrEmpty(e.RoutePattern.RawText))
            .GroupBy(static e => e.RoutePattern.RawText!, StringComparer.OrdinalIgnoreCase)
            .Select(static g => (new TemplateMatcher(TemplateParser.Parse(g.Key), new RouteValueDictionary()),
                g.Any(static e => BevelGuards.HasExplicitGuard(e))))
            .ToArray();

        if (built.Length > 0)
        {
            _matchers = built;
            _registrations = registrations.Count;
        }

        return built;
    }
}

/// <summary>
///     Installs <see cref="BevelHidingFileProvider" /> before the application pipeline (and its static-file middleware) is
///     built, and captures the
///     application's root route builder. Static-file middleware therefore never serves a Bevel-owned URL directly (that
///     would bypass the
///     endpoint's conventions); exported files are served by the endpoints themselves (see
///     <see cref="BevelExportedFileServer" />).
/// </summary>
internal sealed class BevelStartupFilter(
    IWebHostEnvironment environment,
    BevelEndpointRegistry registry) : IStartupFilter
{
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next)
    {
        if (environment.WebRootFileProvider is not BevelHidingFileProvider)
            environment.WebRootFileProvider = new BevelHidingFileProvider(environment.WebRootFileProvider, registry);

        return app =>
        {
            next(app);
            // WebApplication publishes its root route builder here; grouped mappings read their final endpoints from it.
            if (app.Properties.TryGetValue("__EndpointRouteBuilder", out var builder) &&
                builder is IEndpointRouteBuilder routes) registry.RootRouteBuilder ??= routes;
        };
    }
}

/// <summary>
///     Stops Bevel endpoints from claiming GET/HEAD requests for files that exist in the web root (and are not
///     Bevel-owned URLs, which the hiding provider reports as missing). With no endpoint matched, the application's own
///     <c>UseStaticFiles()</c> — wherever it placed it, after its own authorization — serves the file as usual.
///     Bevel never adds or reorders static-file middleware.
/// </summary>
internal sealed class BevelWebRootFileMatcherPolicy(IWebHostEnvironment environment)
    : MatcherPolicy, IEndpointSelectorPolicy
{
    public override int Order => int.MinValue + 100;

    public bool AppliesToEndpoints(IReadOnlyList<Endpoint> endpoints)
    {
        return endpoints.Any(static e => e.Metadata.GetMetadata<BevelEndpointMarker>() is not null);
    }

    public async Task ApplyAsync(HttpContext httpContext, CandidateSet candidates)
    {
        var request = httpContext.Request;
        if (!HttpMethods.IsGet(request.Method) && !HttpMethods.IsHead(request.Method)) return;
        var path = request.Path.Value;
        if (string.IsNullOrEmpty(path) || !Path.HasExtension(path[(path.LastIndexOf('/') + 1)..])) return;

        var file = environment.WebRootFileProvider.GetFileInfo(path);
        if (!file.Exists || file.IsDirectory) return;

        // Invariant: a Bevel endpoint with ANY access guard (authorization, fallback policy, endpoint filters, CORS,
        // rate limiting, antiforgery, ...) always wins over a web-root file; only unguarded endpoints yield.
        var hasFallback = await BevelAuthorization.HasFallbackPolicyAsync(httpContext.RequestServices);
        for (var i = 0; i < candidates.Count; i++)
        {
            var endpoint = candidates[i].Endpoint;
            if (endpoint.Metadata.GetMetadata<BevelEndpointMarker>() is null) continue;
            if (BevelGuards.IsGuarded(endpoint, hasFallback)) continue;
            candidates.SetValidity(i, false);
        }
    }
}

/// <summary>Records that endpoint filters were added to a Bevel endpoint (directly or by a route group).</summary>
internal sealed record BevelFilterGuardMetadata;

/// <summary>Decides whether a Bevel endpoint carries an access guard that a served-around static file would bypass.</summary>
internal static class BevelGuards
{
    private static readonly string[] GuardNamespaces =
    [
        "Microsoft.AspNetCore.Cors", "Microsoft.AspNetCore.RateLimiting", "Microsoft.AspNetCore.Antiforgery",
        "Microsoft.AspNetCore.OutputCaching", "Microsoft.AspNetCore.RequestTimeouts",
        "Microsoft.AspNetCore.Authentication"
    ];

    /// <summary>
    ///     Endpoint filters leave no metadata of their own, so a finalizer inspects the builder's filter factories at
    ///     endpoint-build time (after endpoint- and group-level conventions) and flags the endpoint when any factory was
    ///     not created by Bevel itself (Bevel's own exported-file filter lives in <see cref="BevelEndpointExtensions" />).
    /// </summary>
    public static void TrackFilters(IEndpointConventionBuilder builder)
    {
        builder.Finally(static b =>
        {
            if (b.FilterFactories.Any(static f => !IsBevelOwn(f)))
                b.Metadata.Add(new BevelFilterGuardMetadata());
        });
    }

    private static bool IsBevelOwn(Delegate factory)
    {
        for (var t = factory.Method.DeclaringType; t is not null; t = t.DeclaringType)
            if (t == typeof(BevelEndpointExtensions))
                return true;
        return false;
    }

    /// <summary>Guards declared on the endpoint itself (excludes the fallback policy).</summary>
    public static bool HasExplicitGuard(Endpoint endpoint)
    {
        var metadata = endpoint.Metadata;
        if (metadata.GetMetadata<BevelFilterGuardMetadata>() is not null) return true;
        if (BevelAuthorization.RequiresAuthorization(endpoint, false)) return true;
        foreach (var item in metadata)
        {
            var ns = item.GetType().Namespace;
            if (ns is not null && GuardNamespaces.Any(g => ns.StartsWith(g, StringComparison.Ordinal))) return true;
        }

        return false;
    }

    public static bool IsGuarded(Endpoint endpoint, bool hasFallbackPolicy)
    {
        return HasExplicitGuard(endpoint) || BevelAuthorization.RequiresAuthorization(endpoint, hasFallbackPolicy);
    }
}
