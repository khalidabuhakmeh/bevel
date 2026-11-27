using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Strop;

/// <summary>Endpoint metadata that ties a live endpoint back to the Strop registration that created it.</summary>
internal sealed class StropEndpointMarker(StropEndpointRegistration registration)
{
    public StropEndpointRegistration Registration { get; } = registration;
}

/// <summary>
/// ASP.NET Core endpoint extensions for static pages and files. Every method returns a <see cref="RouteHandlerBuilder"/>
/// that forwards conventions (<c>RequireAuthorization()</c>, <c>RequireCors()</c>, <c>CacheOutput()</c>, <c>WithMetadata()</c>,
/// <c>WithName()</c>, …) to <em>every</em> live endpoint it maps: the primary route, the FlatHtml <c>.html</c> alias and, for
/// <see cref="MapStaticPaged{TPage}"/>, the first-page root route. Conventions apply when the app is hosted by ASP.NET Core;
/// they do not travel with exported static files.
/// </summary>
public static class StropEndpointExtensions
{
    /// <summary>Maps a single static Razor page at <paramref name="pattern"/> (e.g. <c>"/"</c> or <c>"/about"</c>).</summary>
    public static RouteHandlerBuilder MapStatic<TPage>(
        this IEndpointRouteBuilder endpoints,
        [StringSyntax("Route")] string pattern)
        where TPage : IComponent
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        var template = new StropRouteTemplate(pattern);
        if (template.HasTokens)
        {
            throw new InvalidOperationException(
                $"{StropModelMapping.Describe(typeof(TPage), template.Pattern, items: false)}: route '{template.Pattern}' has tokens ({string.Join(", ", template.TokenPaths.Select(t => $"{{{t}}}"))}) but no items. " +
                $"Pass an items delegate: app.MapStatic<{typeof(TPage).Name}>(\"{template.Pattern}\", (IMyData d) => d.Items).");
        }

        RejectPageDirective<TPage>();
        var route = template.Pattern;
        StropEndpointRegistration registration = null!;
        registration = new StropEndpointRegistration(
            route,
            (_, _) =>
            {
                IReadOnlyList<StropStaticRouteEntry> list =
                [
                    new StropStaticRouteEntry(registration.Pattern, (_, _, _) => Task.FromResult(StropResults.Razor<TPage>()))
                ];
                return Task.FromResult(list);
            },
            typeof(TPage))
        {
            Source = "single page"
        };

        return Register(endpoints, registration, MapStropGet(endpoints, route,
            async Task<IResult> (HttpContext http) => await ServedFile(http, registration) ?? StropResults.Razor<TPage>()));
    }

    /// <summary>
    /// Maps one static <typeparamref name="TPage"/> per item returned by <paramref name="items"/>. The item type <c>T</c> comes from the
    /// delegate's declared return type (<c>IEnumerable&lt;T&gt;</c>, <c>IAsyncEnumerable&lt;T&gt;</c>, or <c>Task</c>/<c>ValueTask</c> of those);
    /// the page receives it in its single <c>[Parameter]</c> assignable from <c>T</c> (disambiguate with <see cref="StropModelAttribute"/>).
    /// Route tokens such as <c>{Slug}</c> bind to properties of <c>T</c>. Delegate parameters are resolved from the request/export service
    /// provider, plus <see cref="CancellationToken"/>. Invalid mappings throw at the <c>MapStatic</c> call.
    /// </summary>
    public static RouteHandlerBuilder MapStatic<TPage>(
        this IEndpointRouteBuilder endpoints,
        [StringSyntax("Route")] string pattern,
        Delegate items)
        where TPage : IComponent
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        ArgumentNullException.ThrowIfNull(items);

        var template = new StropRouteTemplate(pattern);
        var what = StropModelMapping.Describe(typeof(TPage), template.Pattern, items: true);
        RejectPageDirective<TPage>();
        RequireToken(template, what, "{Slug}");
        var itemType = StropModelMapping.DiscoverItemType(items, what);
        StropModelMapping.ValidateContract(what, typeof(TPage), itemType, template);

        StropEndpointRegistration registration = null!;
        registration = new StropEndpointRegistration(
            template.Pattern,
            async (sp, ct) =>
            {
                var loaded = await StropDelegateInvoker.LoadItemsAsync(items, sp, ct);
                var entries = new List<StropStaticRouteEntry>(loaded.Count);
                foreach (var item in loaded)
                {
                    var captured = item;
                    entries.Add(new StropStaticRouteEntry(registration.Template!.Bind(item), (_, _, _) =>
                        Task.FromResult(RenderItem<TPage>(captured))));
                }
                return entries;
            },
            typeof(TPage),
            itemType,
            template)
        {
            Source = $"items: {StropModelMapping.Name(itemType)}"
        };

        var builder = MapStropGet(endpoints, template.LiveRoutePattern, async Task<IResult> (HttpContext http, CancellationToken ct) =>
        {
            if (await ServedFile(http, registration) is { } served)
            {
                return served;
            }

            var loaded = await StropDelegateInvoker.LoadItemsAsync(items, http.RequestServices, ct);
            foreach (var item in loaded)
            {
                if (template.Matches(item, http.Request.RouteValues))
                {
                    return RenderItem<TPage>(item);
                }
            }
            return Results.NotFound();
        });

        return Register(endpoints, registration, builder);
    }

    /// <summary>
    /// Maps a single static endpoint using a Minimal API style <c>input → output</c> delegate
    /// returning an <see cref="IResult"/> (such as <see cref="StropResults.Razor{TComponent}(object?, int)"/>,
    /// <see cref="StropResults.Xml"/>, or <see cref="StropResults.Json{T}"/>).
    /// </summary>
    public static RouteHandlerBuilder MapStatic(
        this IEndpointRouteBuilder endpoints,
        [StringSyntax("Route")] string route,
        Delegate handler)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        ArgumentNullException.ThrowIfNull(handler);

        var normalized = StropRouteTemplate.NormalizeRoute(route);
        StropEndpointRegistration registration = null!;
        registration = new StropEndpointRegistration(
            normalized,
            (_, _) =>
            {
                IReadOnlyList<StropStaticRouteEntry> list =
                [
                    new StropStaticRouteEntry(registration.Pattern, async (sp, _, ct) =>
                        StropDelegateInvoker.ToResult(await StropDelegateInvoker.InvokeAsync(handler, sp, ct)))
                ];
                return Task.FromResult(list);
            })
        {
            Source = "handler"
        };

        return Register(endpoints, registration, MapStropGet(endpoints, normalized, handler));
    }

    /// <summary>
    /// Maps a paginated collection onto static Razor pages (e.g. <c>/page/{PageNumber}</c>). <paramref name="items"/> follows the same
    /// rules as <see cref="MapStatic{TPage}(IEndpointRouteBuilder, string, Delegate)"/>; the page receives a
    /// <see cref="StropPagedResult{T}"/> in its single <c>[Parameter]</c> assignable from it. With <paramref name="mapFirstPageAtRoot"/>
    /// the first page is also exported/served at <paramref name="firstPageRoute"/>; conventions apply to that endpoint too.
    /// </summary>
    public static RouteHandlerBuilder MapStaticPaged<TPage>(
        this IEndpointRouteBuilder endpoints,
        [StringSyntax("Route")] string pattern,
        Delegate items,
        int pageSize = 10,
        bool mapFirstPageAtRoot = false,
        [StringSyntax("Route")] string firstPageRoute = "/")
        where TPage : IComponent
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        ArgumentNullException.ThrowIfNull(items);
        if (pageSize <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(pageSize), "Page size must be greater than zero.");
        }

        var template = new StropRouteTemplate(pattern);
        var what = $"MapStaticPaged<{typeof(TPage).Name}>(\"{template.Pattern}\", items)";
        RejectPageDirective<TPage>();
        RequireToken(template, what, "{PageNumber}");
        var itemType = StropModelMapping.DiscoverItemType(items, what);
        var pagedType = typeof(StropPagedResult<>).MakeGenericType(itemType);
        StropModelMapping.ValidateContract(what, typeof(TPage), pagedType, template);

        var normalizedFirst = StropRouteTemplate.NormalizeRoute(firstPageRoute);
        var build = typeof(StropEndpointExtensions).GetMethod(nameof(BuildPages), BindingFlags.NonPublic | BindingFlags.Static)!
            .MakeGenericMethod(itemType);

        async Task<IReadOnlyList<object>> BuildAsync(IServiceProvider sp, CancellationToken ct)
        {
            var loaded = await StropDelegateInvoker.LoadItemsAsync(items, sp, ct);
            return (IReadOnlyList<object>)build.Invoke(null, [loaded, pageSize])!;
        }

        StropEndpointRegistration registration = null!;
        registration = new StropEndpointRegistration(
            template.Pattern,
            async (sp, ct) =>
            {
                var pages = await BuildAsync(sp, ct);
                var entries = new List<StropStaticRouteEntry>(pages.Count);
                for (var i = 0; i < pages.Count; i++)
                {
                    var page = pages[i];
                    var route = mapFirstPageAtRoot && i == 0 ? registration.RootRoute! : registration.Template!.Bind(page);
                    entries.Add(new StropStaticRouteEntry(route, (_, _, _) => Task.FromResult(RenderItem<TPage>(page))));
                }
                return (IReadOnlyList<StropStaticRouteEntry>)entries;
            },
            typeof(TPage),
            pagedType,
            template)
        {
            Source = $"paged collection ({StropModelMapping.Name(itemType)})",
            DeclaredRootRoute = mapFirstPageAtRoot ? normalizedFirst : null
        };

        if (mapFirstPageAtRoot)
        {
            // Page 1 is canonical at the root route: links to it (by item or route values) resolve to the root.
            var firstStub = Activator.CreateInstance(pagedType, Array.CreateInstance(itemType, 0), 1, pageSize, 0, 1);
            registration.Binder = o =>
            {
                var t = registration.Template!;
                return t.Bind(o) == t.Bind(firstStub) ? registration.RootRoute! : t.Bind(o);
            };
        }

        var primary =
            MapStropGet(endpoints, template.LiveRoutePattern, async Task<IResult> (HttpContext http, CancellationToken ct) =>
            {
                if (await ServedFile(http, registration) is { } served)
                {
                    return served;
                }

                var pages = await BuildAsync(http.RequestServices, ct);
                foreach (var page in pages)
                {
                    if (template.Matches(page, http.Request.RouteValues))
                    {
                        // Page 1 lives at the root route only (that is what export writes and links point to).
                        return mapFirstPageAtRoot && ReferenceEquals(page, pages[0])
                            ? Results.Redirect(registration.RootRoute!, permanent: true)
                            : RenderItem<TPage>(page);
                    }
                }
                return Results.NotFound();
            });

        return mapFirstPageAtRoot
            ? Register(endpoints, registration, primary,
                MapStropGet(endpoints, normalizedFirst, async Task<IResult> (HttpContext http, CancellationToken ct) =>
                    await ServedFile(http, registration) ?? RenderItem<TPage>((await BuildAsync(http.RequestServices, ct))[0]),
                    role: new StropPagedRootMarker()))
            : Register(endpoints, registration, primary);
    }

    /// <summary>
    /// First step of every Strop-owned page handler: with exported-file serving on, the verified file (or <c>null</c> to render live).
    /// The check lives inside the handler, which is innermost by construction, so every user endpoint filter (<c>AddEndpointFilter</c>,
    /// filter factories, <c>Finally</c> conventions, group-level filters) has already run. Custom <c>MapStatic(pattern, handler)</c> routes never
    /// serve files: the user's handler always runs.
    /// </summary>
    private static async ValueTask<IResult?> ServedFile(HttpContext http, StropEndpointRegistration registration)
    {
        var server = http.RequestServices.GetService<StropExportedFileServer>();
        return server is null ? null : await server.TryServeAsync(http, registration);
    }

    private static void RejectPageDirective<TPage>() where TPage : IComponent
    {
        var route = typeof(TPage).GetCustomAttributes<Microsoft.AspNetCore.Components.RouteAttribute>(inherit: false).FirstOrDefault();
        if (route is not null)
        {
            throw new InvalidOperationException(
                $"{typeof(TPage).Name} declares @page \"{route.Template}\". Strop pages are routed only by MapStatic in Program.cs; remove the @page directive.");
        }
    }

    private static void RequireToken(StropRouteTemplate template, string what, string example)
    {
        if (!template.HasTokens)
        {
            throw new InvalidOperationException(
                $"{what}: '{template.Pattern}' maps many items but has no route token, so every item would map to the same path. " +
                $"Add one such as '{(template.Pattern == "/" ? "" : template.Pattern)}/{example}'.");
        }
    }

    private static IReadOnlyList<object> BuildPages<T>(IReadOnlyList<object?> loaded, int pageSize)
    {
        var all = loaded.Cast<T>().ToList();
        var totalItems = all.Count;
        var totalPages = Math.Max(1, (int)Math.Ceiling(totalItems / (double)pageSize));
        var pages = new List<object>(totalPages);
        for (var p = 1; p <= totalPages; p++)
        {
            var slice = all.Skip((p - 1) * pageSize).Take(pageSize).ToList();
            pages.Add(new StropPagedResult<T>(slice, p, pageSize, totalItems, totalPages));
        }
        return pages;
    }

    private static IResult RenderItem<TPage>(object? item) where TPage : IComponent
        => StropResults.Razor<TPage>(StropConventionBinder.BindParameters(typeof(TPage), item));

    /// <summary>Adds the registration, tags every live endpoint with it, and returns one builder forwarding conventions to all of them.</summary>
    private static RouteHandlerBuilder Register(
        IEndpointRouteBuilder endpoints,
        StropEndpointRegistration registration,
        RouteHandlerBuilder primary,
        params IEndpointConventionBuilder[] secondaries)
    {
        // Secondary endpoints (paged root route) must not repeat unique endpoint names.
        IEndpointConventionBuilder[] builders =
            [primary, .. secondaries.Select(static b => (IEndpointConventionBuilder)new SecondaryEndpointBuilder(b))];
        endpoints.ServiceProvider.GetRequiredService<StropEndpointRegistry>().Add(registration);

        var marker = new StropEndpointMarker(registration);
        foreach (var builder in builders)
        {
            builder.WithMetadata(marker);
        }

        var registry = endpoints.ServiceProvider.GetRequiredService<StropEndpointRegistry>();
        var grouped = endpoints is RouteGroupBuilder;
        registration.IsGrouped = grouped;
        if (!grouped)
        {
            registry.RootRouteBuilder ??= endpoints;
        }

        // Final endpoints (group prefixes and conventions applied) come from the application's root builder.
        registration.RootAccessor = grouped ? () => registry.RootRouteBuilder : () => endpoints;
        registration.EndpointSource = () =>
        {
            var root = registration.RootAccessor() ?? throw new InvalidOperationException(
                $"Strop cannot read the endpoints of {registration.DisplayName} ('{registration.Pattern}'), which is mapped in a route group, because the application's endpoint builder is not available yet. " +
                "Start the host, or call ExportStaticSiteAsync() on the WebApplication.");
            return root.DataSources
                .SelectMany(static d => d.Endpoints)
                .Where(e => ReferenceEquals(e.Metadata.GetMetadata<StropEndpointMarker>()?.Registration, registration))
                .ToList();
        };

        // Exported files are served from inside the Strop page handlers (see ServedFile), never from a filter, so every user filter runs first.
        // Re-execution (status-code pages, exception handler): ASP.NET Core's filtered pipeline does not invoke the handler when the response
        // status is already >= 400. Reset to 200 for the duration of the endpoint and stash the original; Strop results write the stashed status.
        var result = secondaries.Length == 0 ? primary : new RouteHandlerBuilder(builders);
        result.Finally(endpointBuilder =>
        {
            var inner = endpointBuilder.RequestDelegate;
            if (inner is null)
            {
                return;
            }

            endpointBuilder.RequestDelegate = context =>
            {
                StropReexecution.BeginEndpoint(context);
                return inner(context);
            };
        });
        return result;
    }

    /// <summary>Forwards conventions to an extra endpoint but drops endpoint names, which must be globally unique.</summary>
    private sealed class SecondaryEndpointBuilder(IEndpointConventionBuilder inner) : IEndpointConventionBuilder
    {
        public void Add(Action<EndpointBuilder> convention)
            => inner.Add(b => { convention(b); StripNames(b); });

        public void Finally(Action<EndpointBuilder> finalConvention)
            => inner.Finally(b => { finalConvention(b); StripNames(b); });

        private static void StripNames(EndpointBuilder b)
        {
            for (var i = b.Metadata.Count - 1; i >= 0; i--)
            {
                if (b.Metadata[i] is IEndpointNameMetadata)
                {
                    b.Metadata.RemoveAt(i);
                }
            }
        }
    }

    /// <summary>
    /// MapGet for a Strop live route. When <see cref="StropOptions.OutputStyle"/> is <see cref="StropOutputStyle.FlatHtml"/>,
    /// extensionless routes are also served at <c>&lt;route&gt;.html</c> so the export-shaped links produced by
    /// <see cref="ISiteLinks"/> work in the live app too. The returned builder forwards every convention
    /// (e.g. <c>RequireAuthorization()</c>, <c>RequireCors()</c>, metadata) to both the primary endpoint and its alias,
    /// so the alias can never be less protected than the route it mirrors.
    /// </summary>
    internal static RouteHandlerBuilder MapStropGet(
        IEndpointRouteBuilder endpoints, string pattern, Delegate handler, object? role = null)
    {
        var primary = endpoints.MapMethods(pattern, GetAndHead, handler);
        if (role is not null)
        {
            primary.WithMetadata(role);
        }
        var options = endpoints.ServiceProvider.GetService<Microsoft.Extensions.Options.IOptions<StropOptions>>()?.Value;
        var env = endpoints.ServiceProvider.GetService<Microsoft.Extensions.Hosting.IHostEnvironment>();
        var last = pattern[(pattern.LastIndexOf('/') + 1)..];
        var hasExtension = last.Contains('.');

        // URLs that could coincide with an exported file (MapStaticAssets maps files as literal endpoints) take precedence over them.
        if (pattern == "/" || hasExtension)
        {
            LowerOrder(primary);
        }

        var aliases = new List<IEndpointConventionBuilder>();

        if (pattern == "/")
        {
            // The exported file for "/" is index.html (both output styles).
            aliases.Add(LowerOrder(endpoints.MapMethods("/index.html", GetAndHead, handler)));
        }
        else if (!hasExtension && last.Length > 0)
        {
            if (options?.OutputStyle == StropOutputStyle.FlatHtml)
            {
                aliases.Add(LowerOrder(endpoints.MapMethods(pattern + ".html", GetAndHead, handler)));
            }
            else
            {
                // DirectoryIndex files live at <route>/index.html; serve those URLs from the endpoint, never a stale file.
                aliases.Add(LowerOrder(endpoints.MapMethods(pattern + "/index.html", GetAndHead, handler)));
            }
        }

        // RouteHandlerBuilder's composite constructor applies each convention to all inner builders.
        // Aliases drop endpoint names (they must be unique), so .WithName("x") names the primary route only.
        foreach (var alias in aliases)
        {
            alias.WithMetadata(new StropAliasMarker());
        }

        return new RouteHandlerBuilder([primary, .. aliases.Select(static a => (IEndpointConventionBuilder)new SecondaryEndpointBuilder(a))]);
    }

    private static readonly string[] GetAndHead = ["GET", "HEAD"];

    private static RouteHandlerBuilder LowerOrder(RouteHandlerBuilder builder)
    {
        builder.Add(static b =>
        {
            if (b is RouteEndpointBuilder route)
            {
                route.Order = -1;
            }
        });
        return builder;
    }
}
