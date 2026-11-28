using System.Text.Json;
using System.Text.Json.Serialization;

namespace Bevel;

/// <summary>
///     Shared JSON serializer options used by Bevel prebuild snapshots and generated data containers.
/// </summary>
internal static class BevelJsonDefaults
{
    public static JsonSerializerOptions SnapshotOptions { get; } = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = null,
        WriteIndented = false,
        Converters = { new JsonStringEnumConverter() }
    };
}
