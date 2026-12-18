using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Bevel.Editor.Internal;

internal static class EditorJson
{
    public static readonly JsonSerializerOptions Options = Create();

    private static JsonSerializerOptions Create()
    {
        var o = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            // JavaScriptEncoder.Default escapes '<', '>', '&' so JSON embedded inside <script> can never break out.
            Encoder = JavaScriptEncoder.Default,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            WriteIndented = false
        };
        o.MakeReadOnly(true);
        return o;
    }
}

/// <summary>One editable file reference surfaced on a region (primary file or secondary <c>[Reference]</c> / tuple file).</summary>
internal sealed record EditorFileTargetDto(
    string Path,
    string? Dataset = null,
    string? Role = null,
    int? StartLine = null,
    int? EndLine = null);

/// <summary>One <c>&lt;Editable&gt;</c> region serialized into the page manifest.</summary>
internal sealed record EditorRegionDto(
    int Id,
    string Label,
    EditorFileTargetDto Primary,
    IReadOnlyList<EditorFileTargetDto>? Secondary = null);

internal sealed record EditorPageManifestDto(
    IReadOnlyList<EditorRegionDto> Regions);

internal sealed record EditorPingResponse(
    string BootId,
    bool Watching);

internal sealed record EditorFileReadResponse(
    string Path,
    string Format,
    string Content,
    string Etag,
    int LineCount,
    string? IdeUri = null);

internal sealed record EditorFileWriteRequest(
    string Path,
    string Content,
    string Etag,
    bool Force = false);

internal sealed record EditorFileWriteResponse(
    string Path,
    string Etag,
    bool Watching,
    string BootId);

internal sealed record EditorValidationErrorResponse(
    string Error,
    string Message,
    int? Line = null,
    int? Column = null);

internal sealed record EditorConflictResponse(
    string Error,
    string Message,
    string CurrentEtag,
    string CurrentContent);

internal sealed record EditorErrorResponse(
    string Error,
    string Message);
