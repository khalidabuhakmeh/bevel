using Microsoft.AspNetCore.Builder;

namespace Bevel;

/// <summary>
///     Per-endpoint (or per-group) export conventions (namespace <c>Bevel</c>, next to <c>MapStatic</c>):
///     <c>app.MapStatic&lt;AdminPage&gt;(...).ExcludeFromStaticExport()</c>.
/// </summary>
public static class BevelExportConventions
{
    /// <summary>
    ///     The route is skipped by static export; it is still served by the live app. Links to it from exported pages
    ///     fail the export.
    /// </summary>
    public static TBuilder ExcludeFromStaticExport<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder
    {
        return builder.WithMetadata(new BevelExportMetadata(BevelExportBehavior.Exclude));
    }

    /// <summary>
    ///     Export the route even though it requires authorization on the live app. The exported file is public: static files
    ///     carry no authorization.
    ///     The export logs a warning naming the route.
    /// </summary>
    public static TBuilder AllowStaticExport<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder
    {
        return builder.WithMetadata(new BevelExportMetadata(BevelExportBehavior.AllowProtected));
    }

    /// <summary>
    ///     Marks a static route as an asset that should be rendered and content-hash fingerprinted before Razor pages
    ///     render when <see cref="BevelAssetFingerprintingOptions.Enabled" /> is <c>true</c>.
    /// </summary>
    public static TBuilder FingerprintAsset<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder
    {
        return builder.WithMetadata(new BevelFingerprintAssetMetadata());
    }
}
