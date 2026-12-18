using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Encodings.Web;

namespace Bevel;

/// <summary>Package-owned JSON settings for the dev tools API (never the site's options).</summary>
internal static class DevToolsJson
{
    public const int SchemaVersion = 1;

    public static readonly JsonSerializerOptions Options = Create();

    private static JsonSerializerOptions Create()
    {
        var o = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            Encoder = JavaScriptEncoder.Default,
            DefaultIgnoreCondition = JsonIgnoreCondition.Never,
            WriteIndented = false
        };
        o.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
        o.MakeReadOnly(true);
        return o;
    }
}

internal sealed record DevToolsPanelListItem(string Id, string Title, int Order, DevToolsPanelScope Scope);

internal sealed record DevToolsPanelListEnvelope(
    int SchemaVersion, DateTimeOffset GeneratedAt, string Environment, IReadOnlyList<DevToolsPanelListItem> Panels);

internal sealed record DevToolsPanelEntry(
    string Id,
    string Title,
    int Order,
    DevToolsPanelScope Scope,
    DevToolsPanelStatus Status,
    DevToolsFreshness Freshness,
    DateTimeOffset? AsOf,
    string? Summary,
    int? Count,
    IReadOnlyList<DevToolsBlock> Blocks);

internal sealed record DevToolsActionEntry(
    string Id,
    string Title,
    int Order,
    string Icon,
    DevToolsActionKind Kind,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? Hint);

internal sealed record DevToolsEnvelope(
    int SchemaVersion,
    DateTimeOffset GeneratedAt,
    string Environment,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? Path,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    DevToolsRouteSummary? Route,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? RouteNote,
    IReadOnlyList<DevToolsPanelEntry> Panels,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<DevToolsActionEntry>? Actions = null);

internal sealed record DevToolsErrorEnvelope(int SchemaVersion, string Error);
