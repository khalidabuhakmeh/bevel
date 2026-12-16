using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Bevel;

/// <summary>Endpoint metadata that ties a live endpoint back to the Bevel registration that created it.</summary>
internal sealed class BevelEndpointMarker(BevelEndpointRegistration registration)
{
    public BevelEndpointRegistration Registration { get; } = registration;
}

/// <summary>
///     ASP.NET Core endpoint extensions for static pages and files. Every method returns a
///     <see cref="RouteHandlerBuilder" />
///     that forwards conventions (<c>RequireAuthorization()</c>, <c>RequireCors()</c>, <c>CacheOutput()</c>,
///     <c>WithMetadata()</c>,
///     <c>WithName()</c>, …) to <em>every</em> live endpoint it maps: the primary route, the FlatHtml <c>.html</c> alias
///     and, for
///     <see cref="MapStaticPaged{TPage}" />, the first-page root route. Conventions apply when the app is hosted by
///     ASP.NET Core;
///     they do not travel with exported static files.
/// </summary>
public static class BevelEndpointExtensions
{
    private static readonly string[] GetAndHead = ["GET", "HEAD"];

    /// <summary>Maps a single static Razor page at <paramref name="pattern" /> (e.g. <c>"/"</c> or <c>"/about"</c>).</summary>
    public static RouteHandlerBuilder MapStatic<TPage>(
        this IEndpointRouteBuilder endpoints,
        [StringSyntax("Route")] string pattern)
        where TPage : IComponent
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        var template = new BevelRouteTemplate(pattern);
        if (template.HasTokens)
            throw new InvalidOperationException(
                $"{BevelModelMapping.Describe(typeof(TPage), template.Pattern, false)}: route '{template.Pattern}' has tokens ({string.Join(", ", template.TokenPaths.Select(t => $"{{{t}}}"))}) but no items. " +
                $"Pass an items delegate: app.MapStatic<{typeof(TPage).Name}>(\"{template.Pattern}\", (IMyData d) => d.Items).");

        RejectPageDirective<TPage>();
        var route = template.Pattern;
        BevelEndpointRegistration registration = null!;
        registration = new BevelEndpointRegistration(
            route,
            (_, _) =>
            {
                IReadOnlyList<BevelStaticRouteEntry> list =
                [
                    new(registration.Pattern, (_, _, _) => Task.FromResult(BevelResults.Razor<TPage>()))
                ];
                return Task.FromResult(list);
            },
            typeof(TPage))
        {
            Source = "single page"
        };

        return Register(endpoints, registration, MapBevelGet(endpoints, route,
            async Task<IResult> (HttpContext http) =>
                await ServedFile(http, registration) ?? BevelResults.Razor<TPage>()));
    }

    /// <summary>
    ///     Maps one static <typeparamref name="TPage" /> per item returned by <paramref name="items" />. The item type
    ///     <c>T</c> comes from the
    ///     delegate's declared return type (<c>IEnumerable&lt;T&gt;</c>, <c>IAsyncEnumerable&lt;T&gt;</c>, or <c>Task</c>/
    ///     <c>ValueTask</c> of those);
    ///     the page receives it in its single <c>[Parameter]</c> assignable from <c>T</c> (disambiguate with
    ///     <see cref="ModelAttribute" />).
    ///     Route tokens such as <c>{Slug}</c> bind to properties of <c>T</c>. Delegate parameters are resolved from the
    ///     request/export service
    ///     provider, plus <see cref="CancellationToken" />. Invalid mappings throw at the <c>MapStatic</c> call.
    /// </summary>
    public static RouteHandlerBuilder MapStatic<TPage>(
        this IEndpointRouteBuilder endpoints,
        [StringSyntax("Route")] string pattern,
        Delegate items)
        where TPage : IComponent
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        ArgumentNullException.ThrowIfNull(items);

        var template = new BevelRouteTemplate(pattern);
        var what = BevelModelMapping.Describe(typeof(TPage), template.Pattern, true);
        RejectPageDirective<TPage>();
        RequireToken(template, what, "{Slug}");
        var itemType = BevelModelMapping.DiscoverItemType(items, what);
        BevelModelMapping.ValidateContract(what, typeof(TPage), itemType, template);

        BevelEndpointRegistration registration = null!;
        registration = new BevelEndpointRegistration(
            template.Pattern,
            async (sp, ct) =>
            {
                var loaded = await BevelDelegateInvoker.LoadItemsAsync(items, sp, ct);
                var entries = new List<BevelStaticRouteEntry>(loaded.Count);
                foreach (var item in loaded)
                {
                    var captured = item;
                    entries.Add(new BevelStaticRouteEntry(registration.Template!.Bind(item), (_, _, _) =>
                        Task.FromResult(RenderItem<TPage>(captured)), captured));
                }

                return entries;
            },
            typeof(TPage),
            itemType,
            template)
        {
            Source = $"items: {BevelModelMapping.Name(itemType)}",
            ExpandLimited = async (sp, max, ct) =>
            {
                var loaded = await BevelDelegateInvoker.LoadItemsAsync(items, sp, max, ct);
                var entries = new List<BevelStaticRouteEntry>(loaded.Count);
                foreach (var item in loaded)
                {
                    var captured = item;
                    entries.Add(new BevelStaticRouteEntry(registration.Template!.Bind(item), (_, _, _) =>
                        Task.FromResult(RenderItem<TPage>(captured)), captured));
                }

                return entries;
            }
        };

        var builder = MapBevelGet(endpoints, template.LiveRoutePattern,
            async Task<IResult> (HttpContext http, CancellationToken ct) =>
            {
                if (await ServedFile(http, registration) is { } served) return served;

                var loaded = await BevelDelegateInvoker.LoadItemsAsync(items, http.RequestServices, ct);
                foreach (var item in loaded)
                    if (template.Matches(item, http.Request.RouteValues))
                        return RenderItem<TPage>(item);

                return Results.NotFound();
            });

        return Register(endpoints, registration, builder);
    }

    /// <summary>
    ///     Maps one exportable non-page resource per item returned by <paramref name="items" />, e.g. generated images at
    ///     <c>/og/{Slug}.png</c>. It is the item-per-route counterpart of
    ///     <see cref="MapStatic(IEndpointRouteBuilder, string, Delegate)" />: <paramref name="items" /> follows the same rules
    ///     as for <see cref="MapStatic{TPage}(IEndpointRouteBuilder, string, Delegate)" /> and route tokens bind to
    ///     properties of <typeparamref name="TItem" />. <paramref name="render" /> returns any <see cref="IResult" />; binary
    ///     payloads such as <c>Results.Bytes(content, "image/png")</c> are exported byte for byte. Routes go through the
    ///     export manifest, hash de-duplication and atomic commit like any page. A route whose last segment has a file
    ///     extension gets no <c>.html</c> alias.
    ///     <para>
    ///         To leave an item out (no live route, no exported file), return <c>false</c> from <paramref name="include" />;
    ///         it runs per item in both the export and live requests. <paramref name="render" /> must always return a result.
    ///         Items are not registered for <see cref="ISiteLinks.To(object)" />, so they never make page links ambiguous.
    ///     </para>
    /// </summary>
    /// <typeparam name="TItem">The item type, which must match the items delegate's element type.</typeparam>
    /// <param name="endpoints">The endpoint route builder.</param>
    /// <param name="pattern">Route with at least one token, e.g. <c>/og/{Slug}.png</c>.</param>
    /// <param name="items">Delegate returning the items; its parameters resolve from services.</param>
    /// <param name="render">Produces the response for one item.</param>
    /// <param name="include">Optional per-item filter; <c>null</c> includes every item.</param>
    public static RouteHandlerBuilder MapStaticItems<TItem>(
        this IEndpointRouteBuilder endpoints,
        [StringSyntax("Route")] string pattern,
        Delegate items,
        Func<TItem, IServiceProvider, CancellationToken, Task<IResult>> render,
        Func<TItem, bool>? include = null)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(render);

        var template = new BevelRouteTemplate(pattern);
        var what = $"MapStaticItems<{typeof(TItem).Name}>(\"{template.Pattern}\", items)";
        RequireToken(template, what, "{Slug}");
        var itemType = BevelModelMapping.DiscoverItemType(items, what);
        if (!typeof(TItem).IsAssignableFrom(itemType))
            throw new InvalidOperationException(
                $"{what}: the items delegate returns {BevelModelMapping.Name(itemType)} items, which cannot be passed to a renderer taking {BevelModelMapping.Name(typeof(TItem))}.");
        BevelModelMapping.ValidateTokens(what, itemType, template);

        async Task<List<TItem>> LoadAsync(IServiceProvider sp, CancellationToken ct, int? max = null)
        {
            var loaded = await BevelDelegateInvoker.LoadItemsAsync(items, sp, max, ct);
            var list = new List<TItem>(loaded.Count);
            foreach (var item in loaded.Cast<TItem>())
                if (include is null || include(item))
                    list.Add(item);
            return list;
        }

        BevelEndpointRegistration registration = null!;
        registration = new BevelEndpointRegistration(
            template.Pattern,
            async (sp, ct) =>
            {
                var loaded = await LoadAsync(sp, ct);
                var entries = new List<BevelStaticRouteEntry>(loaded.Count);
                foreach (var item in loaded)
                {
                    var captured = item;
                    entries.Add(new BevelStaticRouteEntry(registration.Template!.Bind(item),
                        (esp, _, ect) => render(captured, esp, ect), captured));
                }

                return entries;
            },
            template: template)
        {
            Source = $"items: {BevelModelMapping.Name(itemType)} (resource)",
            // Bounds the items read (before the include filter), so a filtered source may yield fewer than max.
            ExpandLimited = async (sp, max, ct) =>
            {
                var loaded = await LoadAsync(sp, ct, max);
                var entries = new List<BevelStaticRouteEntry>(loaded.Count);
                foreach (var item in loaded)
                {
                    var captured = item;
                    entries.Add(new BevelStaticRouteEntry(registration.Template!.Bind(item),
                        (esp, _, ect) => render(captured, esp, ect), captured));
                }

                return entries;
            }
        };

        var builder = MapBevelGet(endpoints, template.LiveRoutePattern,
            async Task<IResult> (HttpContext http, CancellationToken ct) =>
            {
                if (await ServedFile(http, registration, false) is { } served) return served; // handler route: no slash redirect

                foreach (var item in await LoadAsync(http.RequestServices, ct))
                    if (template.Matches(item, http.Request.RouteValues))
                    {
                        http.RequestServices.GetService<BevelPageContext>()?.Set(http.Request.Path.Value ?? "/", item, null);
                        return await render(item, http.RequestServices, ct);
                    }

                return Results.NotFound();
            });

        return Register(endpoints, registration, builder);
    }

    /// <summary>
    ///     Maps a single static endpoint using a Minimal API style <c>input → output</c> delegate
    ///     returning an <see cref="IResult" /> (such as <see cref="BevelResults.Razor{TComponent}(object?, int)" />,
    ///     <see cref="BevelResults.Xml" />, or <see cref="BevelResults.Json{T}" />).
    /// </summary>
    public static RouteHandlerBuilder MapStatic(
        this IEndpointRouteBuilder endpoints,
        [StringSyntax("Route")] string route,
        Delegate handler)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        ArgumentNullException.ThrowIfNull(handler);

        var normalized = BevelRouteTemplate.NormalizeRoute(route);
        BevelEndpointRegistration registration = null!;
        registration = new BevelEndpointRegistration(
            normalized,
            (_, _) =>
            {
                IReadOnlyList<BevelStaticRouteEntry> list =
                [
                    new(registration.Pattern, async (sp, http, ct) =>
                        BevelDelegateInvoker.ToResult(await BevelDelegateInvoker.InvokeAsync(handler, sp, ct, http)))
                ];
                return Task.FromResult(list);
            })
        {
            Source = "handler"
        };

        return Register(endpoints, registration, MapBevelGet(endpoints, normalized, handler), handler: handler);
    }

    /// <summary>
    ///     Maps a paginated collection onto static Razor pages (e.g. <c>/page/{PageNumber}</c>). <paramref name="items" />
    ///     follows the same
    ///     rules as <see cref="MapStatic{TPage}(IEndpointRouteBuilder, string, Delegate)" />; the page receives a
    ///     <see cref="BevelPagedResult{T}" /> in its single <c>[Parameter]</c> assignable from it. With
    ///     <paramref name="mapFirstPageAtRoot" />
    ///     the first page is also exported/served at <paramref name="firstPageRoute" />; conventions apply to that endpoint
    ///     too.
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
            throw new ArgumentOutOfRangeException(nameof(pageSize), "Page size must be greater than zero.");

        var template = new BevelRouteTemplate(pattern);
        var what = $"MapStaticPaged<{typeof(TPage).Name}>(\"{template.Pattern}\", items)";
        RejectPageDirective<TPage>();
        RequireToken(template, what, "{PageNumber}");
        var itemType = BevelModelMapping.DiscoverItemType(items, what);
        var pagedType = typeof(BevelPagedResult<>).MakeGenericType(itemType);
        BevelModelMapping.ValidateContract(what, typeof(TPage), pagedType, template);

        var normalizedFirst = BevelRouteTemplate.NormalizeRoute(firstPageRoute);
        var build = typeof(BevelEndpointExtensions).GetMethod(nameof(BuildPages),
                BindingFlags.NonPublic | BindingFlags.Static)!
            .MakeGenericMethod(itemType);

        BevelEndpointRegistration registration = null!;

        async Task<IReadOnlyList<object>> BuildAsync(IServiceProvider sp, CancellationToken ct, int? maxPages = null)
        {
            // Bounded: reading maxPages * pageSize items yields at most maxPages pages.
            int? maxItems = maxPages is { } mp ? (int)Math.Min(int.MaxValue, (long)Math.Max(mp, 1) * pageSize) : null;
            var loaded = await BevelDelegateInvoker.LoadItemsAsync(items, sp, maxItems, ct);
            return (IReadOnlyList<object>)build.Invoke(null, [loaded, pageSize])!;
        }

        async Task<IReadOnlyList<BevelStaticRouteEntry>> ExpandPagesAsync(IServiceProvider sp, CancellationToken ct,
            int? maxPages)
        {
            var pages = await BuildAsync(sp, ct, maxPages);
            var count = maxPages is { } m ? Math.Min(pages.Count, m) : pages.Count;
            var entries = new List<BevelStaticRouteEntry>(count);
            for (var i = 0; i < count; i++)
            {
                var page = pages[i];
                var route = mapFirstPageAtRoot && i == 0
                    ? registration.RootRoute!
                    : registration.Template!.Bind(page);
                entries.Add(new BevelStaticRouteEntry(route,
                    (_, _, _) => Task.FromResult(RenderItem<TPage>(page)), page));
            }

            return entries;
        }

        registration = new BevelEndpointRegistration(
            template.Pattern,
            (sp, ct) => ExpandPagesAsync(sp, ct, null),
            typeof(TPage),
            pagedType,
            template)
        {
            Source = $"paged collection ({BevelModelMapping.Name(itemType)})",
            DeclaredRootRoute = mapFirstPageAtRoot ? normalizedFirst : null,
            ExpandLimited = (sp, max, ct) => ExpandPagesAsync(sp, ct, max)
        };

        object? firstStub = null;
        if (mapFirstPageAtRoot)
        {
            // Page 1 is canonical at the root route: links to it (by item or route values) resolve to the root.
            firstStub = Activator.CreateInstance(pagedType, Array.CreateInstance(itemType, 0), 1, pageSize, 0, 1);
            registration.Binder = o =>
            {
                var t = registration.Template!;
                return t.Bind(o) == t.Bind(firstStub) ? registration.RootRoute! : t.Bind(o);
            };
        }

        var primary =
            MapBevelGet(endpoints, template.LiveRoutePattern,
                async Task<IResult> (HttpContext http, CancellationToken ct) =>
                {
                    // Page 1 (either slash form) goes straight to the canonical root in one hop, so the slash
                    // redirect is skipped for it; every other page gets the slash redirect first.
                    var isFirstPage = firstStub is not null && template.Matches(firstStub, http.Request.RouteValues);
                    if (await ServedFile(http, registration, !isFirstPage) is { } served) return served;

                    var pages = await BuildAsync(http.RequestServices, ct);
                    foreach (var page in pages)
                        if (template.Matches(page, http.Request.RouteValues))
                        {
                            if (!mapFirstPageAtRoot || !ReferenceEquals(page, pages[0])) return RenderItem<TPage>(page);

                            // Page 1 lives at the root route only (that is what export writes and links point to).
                            // Same shaping and path-base precedence as ISiteLinks (configured PathBase, else Request.PathBase).
                            var root = http.RequestServices.GetService<ISiteLinks>() is SiteLinks sl
                                ? sl.Format(registration.RootRoute!)
                                : registration.RootRoute!;
                            // A path base such as "/\host" would make the target another origin: render page 1 instead.
                            return BevelSafeUrl.IsLocal(root)
                                ? Results.Redirect(root, true)
                                : RenderItem<TPage>(page);
                        }

                    return Results.NotFound();
                });

        return mapFirstPageAtRoot
            ? Register(endpoints, registration, primary,
                MapBevelGet(endpoints, normalizedFirst, async Task<IResult> (HttpContext http, CancellationToken ct) =>
                        await ServedFile(http, registration) ??
                        RenderItem<TPage>((await BuildAsync(http.RequestServices, ct))[0]),
                    new BevelPagedRootMarker()))
            : Register(endpoints, registration, primary);
    }

    /// <summary>
    ///     First step of every Bevel-owned page handler: with exported-file serving on, the verified file (or <c>null</c> to
    ///     render live).
    ///     The check lives inside the handler, which is innermost by construction, so every user endpoint filter (
    ///     <c>AddEndpointFilter</c>,
    ///     filter factories, <c>Finally</c> conventions, group-level filters) has already run. Handler
    ///     routes (<c>MapStatic(pattern, handler)</c>) are served by an innermost endpoint filter instead.
    ///     <paramref name="slashRedirect" /> is <c>true</c> only for component page endpoints; handler routes pass <c>false</c>.
    /// </summary>
    private static async ValueTask<IResult?> ServedFile(HttpContext http, BevelEndpointRegistration registration,
        bool slashRedirect = true)
    {
        if (slashRedirect && BevelCanonicalSlash.TryRedirect(http) is { } redirect) return redirect;
        var server = http.RequestServices.GetService<BevelExportedFileServer>();
        return server is null ? null : await server.TryServeAsync(http, registration);
    }

    /// <summary>
    ///     Handler routes (<c>MapStatic(pattern, handler)</c>): the handler is the user's own delegate, so its parameter binding must
    ///     stay untouched and Bevel cannot put the file check inside it as it does for pages. Instead, once every convention has
    ///     run (this is a <c>Finally</c> convention) the request delegate is rebuilt from the same handler with the final filter
    ///     list plus one Bevel filter appended last. That makes it the innermost filter: user filters, authorization, CORS and
    ///     output caching have all run when it serves the verified file or lets the handler run.
    /// </summary>
    private static RequestDelegate? ServeExportedFiles(IServiceProvider services, RouteEndpointBuilder builder,
        Delegate handler, BevelEndpointRegistration registration)
    {
        builder.FilterFactories.Add((_, next) => async invocation =>
            await ServedFile(invocation.HttpContext, registration, false) ?? await next(invocation));
        var options = new RequestDelegateFactoryOptions
        {
            ServiceProvider = services,
            RouteParameterNames = builder.RoutePattern.Parameters.Select(static p => p.Name).ToArray(),
            ThrowOnBadRequest = services.GetService<IOptions<RouteHandlerOptions>>()?.Value.ThrowOnBadRequest ?? false,
            DisableInferBodyFromParameters = true, // Bevel handler routes answer GET and HEAD only
            EndpointBuilder = builder
        };
        return RequestDelegateFactory.Create(handler, options).RequestDelegate;
    }

    private static void RejectPageDirective<TPage>() where TPage : IComponent
    {
        var route = typeof(TPage).GetCustomAttributes<RouteAttribute>(false).FirstOrDefault();
        if (route is not null)
            throw new InvalidOperationException(
                $"{typeof(TPage).Name} declares @page \"{route.Template}\". Bevel pages are routed only by MapStatic in Program.cs; remove the @page directive.");
    }

    private static void RequireToken(BevelRouteTemplate template, string what, string example)
    {
        if (!template.HasTokens)
            throw new InvalidOperationException(
                $"{what}: '{template.Pattern}' maps many items but has no route token, so every item would map to the same path. " +
                $"Add one such as '{(template.Pattern == "/" ? "" : template.Pattern)}/{example}'.");
    }

    private static IReadOnlyList<object> BuildPages<T>(IReadOnlyList<object?> loaded, int pageSize)
    {
        var all = loaded.Cast<T>().ToList();
        var totalItems = all.Count;
        var totalPages = Math.Max(1, (int)Math.Ceiling(totalItems / (double)pageSize));
        var pages = new List<object>(totalPages);
        for (var p = 1; p <= totalPages; p++)
        {
            var start = (p - 1) * pageSize;
            var slice = all.GetRange(start, Math.Min(pageSize, totalItems - start));
            pages.Add(new BevelPagedResult<T>(slice, p, pageSize, totalItems, totalPages));
        }

        return pages;
    }

    private static IResult RenderItem<TPage>(object? item) where TPage : IComponent
    {
        return new BevelRazorResult(typeof(TPage),
            BevelResults.ToParameterDictionary(BevelConventionBinder.BindParameters(typeof(TPage), item))) { Item = item };
    }

    /// <summary>
    ///     Adds the registration, tags every live endpoint with it, and returns one builder forwarding conventions to all
    ///     of them.
    /// </summary>
    private static RouteHandlerBuilder Register(
        IEndpointRouteBuilder endpoints,
        BevelEndpointRegistration registration,
        RouteHandlerBuilder primary,
        params IEndpointConventionBuilder[] secondaries)
    {
        return Register(endpoints, registration, primary, null, secondaries);
    }

    private static RouteHandlerBuilder Register(
        IEndpointRouteBuilder endpoints,
        BevelEndpointRegistration registration,
        RouteHandlerBuilder primary,
        Delegate? handler,
        params IEndpointConventionBuilder[] secondaries)
    {
        // Secondary endpoints (paged root route) must not repeat unique endpoint names.
        IEndpointConventionBuilder[] builders =
            [primary, .. secondaries.Select(static b => (IEndpointConventionBuilder)new SecondaryEndpointBuilder(b))];
        endpoints.ServiceProvider.GetRequiredService<BevelEndpointRegistry>().Add(registration);

        var marker = new BevelEndpointMarker(registration);
        foreach (var builder in builders) builder.WithMetadata(marker);

        var registry = endpoints.ServiceProvider.GetRequiredService<BevelEndpointRegistry>();
        var grouped = endpoints is RouteGroupBuilder;
        registration.IsGrouped = grouped;
        registration.Registry = registry;
        if (!grouped) registry.RootRouteBuilder ??= endpoints;

        // Final endpoints (group prefixes and conventions applied) come from the application's root builder.
        registration.RootAccessor = grouped ? () => registry.RootRouteBuilder : () => endpoints;
        registration.EndpointSource = () =>
        {
            var root = registration.RootAccessor() ?? throw new InvalidOperationException(
                $"Bevel cannot read the endpoints of {registration.DisplayName} ('{registration.Pattern}'), which is mapped in a route group, because the application's endpoint builder is not available yet. " +
                "Start the host, or call ExportStaticSiteAsync() on the WebApplication.");
            return registry.EndpointsOf(root, registration);
        };

        // Exported files are served from inside the Bevel page handlers (see ServedFile), never from a filter, so every user filter runs first.
        // Re-execution (status-code pages, exception handler): ASP.NET Core's filtered pipeline does not invoke the handler when the response
        // status is already >= 400. Reset to 200 for the duration of the endpoint and stash the original; Bevel results write the stashed status.
        var result = secondaries.Length == 0 ? primary : new RouteHandlerBuilder(builders);
        result.Finally(endpointBuilder =>
        {
            var inner = endpointBuilder.RequestDelegate;
            if (inner is null) return;

            if (handler is not null && endpointBuilder is RouteEndpointBuilder routeBuilder)
                inner = ServeExportedFiles(endpoints.ServiceProvider, routeBuilder, handler, registration) ?? inner;

            endpointBuilder.RequestDelegate = context =>
            {
                context.RequestServices.GetService<BevelPageContext>()
                    ?.Set(context.Request.Path.Value ?? "/", null, null, BevelReexecution.IsReexecuting(context));
                BevelReexecution.BeginEndpoint(context);
                return inner(context);
            };
        });
        return result;
    }

    /// <summary>
    ///     MapGet for a Bevel live route. When <see cref="BevelOptions.OutputStyle" /> is
    ///     <see cref="BevelOutputStyle.FlatHtml" />,
    ///     extensionless routes are also served at <c>&lt;route&gt;.html</c> so the export-shaped links produced by
    ///     <see cref="ISiteLinks" /> work in the live app too. The returned builder forwards every convention
    ///     (e.g. <c>RequireAuthorization()</c>, <c>RequireCors()</c>, metadata) to both the primary endpoint and its alias,
    ///     so the alias can never be less protected than the route it mirrors.
    /// </summary>
    internal static RouteHandlerBuilder MapBevelGet(
        IEndpointRouteBuilder endpoints, string pattern, Delegate handler, object? role = null)
    {
        var primary = endpoints.MapMethods(pattern, GetAndHead, handler);
        if (role is not null) primary.WithMetadata(role);
        var options = endpoints.ServiceProvider.GetService<IOptions<BevelOptions>>()?.Value;
        var env = endpoints.ServiceProvider.GetService<IHostEnvironment>();
        var last = pattern[(pattern.LastIndexOf('/') + 1)..];
        var hasExtension = last.Contains('.');

        // URLs that could coincide with an exported file (MapStaticAssets maps files as literal endpoints) take precedence over them.
        if (pattern == "/" || hasExtension) LowerOrder(primary);

        var aliases = new List<IEndpointConventionBuilder>();

        if (pattern == "/")
        {
            // The exported file for "/" is index.html (both output styles).
            aliases.Add(LowerOrder(endpoints.MapMethods("/index.html", GetAndHead, handler)));
        }
        else if (!hasExtension && last.Length > 0 && !last.StartsWith("{*", StringComparison.Ordinal)) // a catch-all has no valid '/index.html' alias
        {
            if (options?.OutputStyle == BevelOutputStyle.FlatHtml)
                aliases.Add(LowerOrder(endpoints.MapMethods(pattern + ".html", GetAndHead, handler)));
            else
                // DirectoryIndex files live at <route>/index.html; serve those URLs from the endpoint, never a stale file.
                aliases.Add(LowerOrder(endpoints.MapMethods(pattern + "/index.html", GetAndHead, handler)));
        }

        BevelGuards.TrackFilters(primary);
        foreach (var alias in aliases) BevelGuards.TrackFilters(alias);

        // RouteHandlerBuilder's composite constructor applies each convention to all inner builders.
        // Aliases drop endpoint names (they must be unique), so .WithName("x") names the primary route only.
        foreach (var alias in aliases) alias.WithMetadata(new BevelAliasMarker());

        return new RouteHandlerBuilder([
            primary, .. aliases.Select(static a => (IEndpointConventionBuilder)new SecondaryEndpointBuilder(a))
        ]);
    }

    private static RouteHandlerBuilder LowerOrder(RouteHandlerBuilder builder)
    {
        builder.Add(static b =>
        {
            if (b is RouteEndpointBuilder route) route.Order = -1;
        });
        return builder;
    }

    /// <summary>Forwards conventions to an extra endpoint but drops endpoint names, which must be globally unique.</summary>
    private sealed class SecondaryEndpointBuilder(IEndpointConventionBuilder inner) : IEndpointConventionBuilder
    {
        public void Add(Action<EndpointBuilder> convention)
        {
            inner.Add(b =>
            {
                convention(b);
                StripNames(b);
            });
        }

        public void Finally(Action<EndpointBuilder> finalConvention)
        {
            inner.Finally(b =>
            {
                finalConvention(b);
                StripNames(b);
            });
        }

        private static void StripNames(EndpointBuilder b)
        {
            for (var i = b.Metadata.Count - 1; i >= 0; i--)
                if (b.Metadata[i] is IEndpointNameMetadata)
                    b.Metadata.RemoveAt(i);
        }
    }
}
