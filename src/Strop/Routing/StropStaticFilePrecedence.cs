using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Template;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Primitives;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Strop;

/// <summary>
/// Hides files at URLs that Strop endpoints serve (including the manifest) from the web root file provider, so
/// <c>UseStaticFiles()</c>/<c>UseDefaultFiles()</c> can never serve a stale exported file — regardless of where they sit relative to routing.
/// </summary>
internal sealed class StropHidingFileProvider(IFileProvider inner, StropEndpointRegistry registry) : IFileProvider
{
    private TemplateMatcher[]? _matchers;
    private int _registrations = -1;

    public IFileInfo GetFileInfo(string subpath)
    {
        var path = subpath.StartsWith('/') ? subpath : "/" + subpath;
        return IsHidden(path) ? new NotFoundFileInfo(subpath) : inner.GetFileInfo(subpath);
    }

    public IDirectoryContents GetDirectoryContents(string subpath) => inner.GetDirectoryContents(subpath);

    public IChangeToken Watch(string filter) => inner.Watch(filter);

    private bool IsHidden(string path)
    {
        if (path[(path.LastIndexOf('/') + 1)..].StartsWith(".strop-output", StringComparison.OrdinalIgnoreCase))
        {
            return true; // manifest and lock file
        }

        var matchers = Matchers();
        // A directory-style file (<route>/index.html) is also stale when the route exists without it (e.g. output style changed).
        var candidates = path.EndsWith("/index.html", StringComparison.OrdinalIgnoreCase)
            ? new[] { path, path.Length == "/index.html".Length ? "/" : path[..^"/index.html".Length] }
            : [path];
        foreach (var candidate in candidates)
        {
            var pathString = new PathString(candidate);
            foreach (var matcher in matchers)
            {
                if (matcher.TryMatch(pathString, new RouteValueDictionary()))
                {
                    return true;
                }
            }
        }
        return false;
    }

    private TemplateMatcher[] Matchers()
    {
        var registrations = registry.Registrations;
        if (_matchers is not null && _registrations == registrations.Count)
        {
            return _matchers;
        }

        var built = registrations
            .SelectMany(static r => r.EndpointSource?.Invoke() ?? [])
            .OfType<RouteEndpoint>()
            .Select(static e => e.RoutePattern.RawText)
            .Where(static t => !string.IsNullOrEmpty(t))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(static t => new TemplateMatcher(TemplateParser.Parse(t!), new RouteValueDictionary()))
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
/// Installs <see cref="StropHidingFileProvider"/> before the application pipeline (and its static-file middleware) is built, and captures the
/// application's root route builder. Static-file middleware therefore never serves a Strop-owned URL directly (that would bypass the
/// endpoint's conventions); exported files are served by the endpoints themselves (see <see cref="StropExportedFileServer"/>).
/// </summary>
internal sealed class StropStartupFilter(
    IWebHostEnvironment environment,
    StropEndpointRegistry registry) : IStartupFilter
{
    public Action<Microsoft.AspNetCore.Builder.IApplicationBuilder> Configure(Action<Microsoft.AspNetCore.Builder.IApplicationBuilder> next)
    {
        if (environment.WebRootFileProvider is not StropHidingFileProvider)
        {
            environment.WebRootFileProvider = new StropHidingFileProvider(environment.WebRootFileProvider, registry);
        }

        return app =>
        {
            next(app);
            // WebApplication publishes its root route builder here; grouped mappings read their final endpoints from it.
            if (app.Properties.TryGetValue("__EndpointRouteBuilder", out var builder) && builder is Microsoft.AspNetCore.Routing.IEndpointRouteBuilder routes)
            {
                registry.RootRouteBuilder ??= routes;
            }
        };
    }
}
