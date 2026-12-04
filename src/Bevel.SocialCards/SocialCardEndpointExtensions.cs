using System.Diagnostics.CodeAnalysis;
using Bevel.SocialCards.Internal;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Bevel.SocialCards;

/// <summary>Maps social card images as Bevel static routes (served live, exported as ordinary files).</summary>
public static class SocialCardEndpointExtensions
{
    /// <summary>
    ///     Maps one PNG per item returned by <paramref name="items"/> (same rules as <c>MapStaticItems</c>; route tokens bind to
    ///     item properties). <paramref name="selector"/> is the only source of card data; returning <c>null</c> skips the
    ///     item (no route, no image). Requires <c>AddBevelSocialCards</c>.
    /// </summary>
    /// <example><code>app.MapSocialCards&lt;Post&gt;("/cards/{Slug}.png", (IPosts p) =&gt; p.Items, post =&gt; new SocialCardData { Title = post.Title });</code></example>
    public static SocialCardMappingBuilder MapSocialCards<TItem>(
        this IEndpointRouteBuilder endpoints,
        [StringSyntax("Route")] string pattern,
        Delegate items,
        Func<TItem, SocialCardData?> selector)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(selector);

        var config = new SocialCardMappingConfig();
        var urls = endpoints.ServiceProvider.GetRequiredService<SocialCardUrls>();
        var normalized = pattern.StartsWith('/') ? pattern : "/" + pattern;
        var itemsLoader = items;
        var mapping = urls.RegisterItems(typeof(TItem), normalized, item => selector((TItem)item) is not null,
            () =>
            {
                using var scope = endpoints.ServiceProvider.CreateScope();
                return BevelDelegateInvoker.LoadItemsAsync(itemsLoader, scope.ServiceProvider, CancellationToken.None).GetAwaiter().GetResult();
            },
            async (max, ct) =>
            {
                // Dev tools sampling: bounded, lazy read; bypasses the membership cache.
                using var scope = endpoints.ServiceProvider.CreateScope();
                return await BevelDelegateInvoker.LoadItemsAsync(itemsLoader, scope.ServiceProvider, max, ct).ConfigureAwait(false);
            });

        var builder = endpoints.MapStaticItems<TItem>(
            normalized,
            items,
            async (item, sp, ct) =>
            {
                config.Freeze();
                if (selector(item) is not { } data) return Results.NotFound();
                var png = await sp.GetRequiredService<SocialCardGenerator>()
                    .GenerateAsync(mapping.Template.Bind(item), data, config, sp, ct).ConfigureAwait(false);
                return new SocialCardPngResult(png);
            },
            include: item => selector(item) is not null);

        return new SocialCardMappingBuilder(builder, config, mapping);
    }

    /// <summary>
    ///     Maps one PNG at <paramref name="route"/> (for example <c>/cards/home.png</c>) from <paramref name="selector"/>.
    ///     The selector must return data: unlike <see cref="MapSocialCards{TItem}"/> a single route cannot be skipped, so a
    ///     <c>null</c> result fails with BEVEL103 (remove the mapping to skip). Requires <c>AddBevelSocialCards</c>.
    /// </summary>
    public static SocialCardMappingBuilder MapSocialCard(
        this IEndpointRouteBuilder endpoints,
        [StringSyntax("Route")] string route,
        Func<IServiceProvider, SocialCardData?> selector)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        ArgumentNullException.ThrowIfNull(selector);

        var config = new SocialCardMappingConfig();
        var normalized = route.StartsWith('/') ? route : "/" + route;
        endpoints.ServiceProvider.GetRequiredService<SocialCardUrls>().RegisterRoute(normalized);

        async Task<IResult> Handle(HttpContext http, CancellationToken ct)
        {
            config.Freeze();
            var sp = http.RequestServices;
            var data = selector(sp) ?? throw new BevelSocialCardException(Diagnostics.RenderFailure,
                $"The selector for single route '{normalized}' returned null. MapSocialCard cannot skip a route; return card data or remove the mapping.");
            var png = await sp.GetRequiredService<SocialCardGenerator>().GenerateAsync(normalized, data, config, sp, ct).ConfigureAwait(false);
            return new SocialCardPngResult(png);
        }

        return new SocialCardMappingBuilder(endpoints.MapStatic(normalized, Handle), config);
    }
}
