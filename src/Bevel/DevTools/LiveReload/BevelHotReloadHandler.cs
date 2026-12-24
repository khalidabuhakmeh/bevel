using System.Reflection.Metadata;

[assembly: MetadataUpdateHandler(typeof(Bevel.BevelHotReloadHandler))]

namespace Bevel;

/// <summary>
///     Clears Bevel reflection caches and notifies connected Development browsers over <c>/_bevel/live</c>
///     whenever .NET Hot Reload applies a <c>.razor</c> or <c>.cs</c> metadata delta.
/// </summary>
internal static class BevelHotReloadHandler
{
    public static void ClearCache(Type[]? updatedTypes)
    {
        BevelResults.ClearCache();
        BevelConventionBinder.ClearCache();
        BevelRouteTemplate.ClearCache();
    }

    public static void UpdateApplication(Type[]? updatedTypes)
    {
        DevLiveReloadHub.BroadcastHotReload();
    }
}
