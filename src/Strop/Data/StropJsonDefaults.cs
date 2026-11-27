using System.Text.Json;
using System.Text.Json.Serialization;

namespace Strop;

/// <summary>
///     Shared JSON serializer options used by Strop prebuild snapshots and generated data containers.
/// </summary>
internal static class StropJsonDefaults
{
    public static JsonSerializerOptions SnapshotOptions { get; } = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = null,
        WriteIndented = false,
        Converters = { new JsonStringEnumConverter() }
    };
}
