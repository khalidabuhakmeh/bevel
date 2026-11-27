using Microsoft.AspNetCore.Builder;

namespace Strop;

/// <summary>
///     Per-endpoint (or per-group) export conventions (namespace <c>Strop</c>, next to <c>MapStatic</c>):
///     <c>app.MapStatic&lt;AdminPage&gt;(...).ExcludeFromStaticExport()</c>.
/// </summary>
public static class StropExportConventions
{
    /// <summary>
    ///     The route is skipped by static export; it is still served by the live app. Links to it from exported pages
    ///     fail the export.
    /// </summary>
    public static TBuilder ExcludeFromStaticExport<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder
    {
        return builder.WithMetadata(new StropExportMetadata(StropExportBehavior.Exclude));
    }

    /// <summary>
    ///     Export the route even though it requires authorization on the live app. The exported file is public: static files
    ///     carry no authorization.
    ///     The export logs a warning naming the route.
    /// </summary>
    public static TBuilder AllowStaticExport<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder
    {
        return builder.WithMetadata(new StropExportMetadata(StropExportBehavior.AllowProtected));
    }
}
