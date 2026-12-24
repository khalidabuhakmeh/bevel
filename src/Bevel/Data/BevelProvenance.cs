using System.Text.Json;
using System.Text.Json.Serialization;

namespace Bevel;

/// <summary>
///     Development-only provenance sidecar written by <c>Bevel.Prebuild</c> as <c>bevel-provenance.json</c> (copied
///     next to the app as <c>&lt;AssemblyName&gt;.bevel-provenance.json</c> in Development builds; never embedded in the
///     assembly and never published). Maps datasets and list items back to project-relative source files and line ranges.
/// </summary>
internal sealed record BevelProvenanceSnapshot(
    int SchemaVersion,
    IReadOnlyList<BevelDatasetProvenance> Datasets)
{
    public const int CurrentSchemaVersion = 1;

    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = false
    };
}

/// <summary>Provenance record for a single dataset.</summary>
/// <param name="Name">Dataset property name on the generated site data interface.</param>
/// <param name="Kind">Dataset kind (<c>json</c>, <c>yaml</c>, <c>xml</c>, <c>markdown</c>, <c>loader</c>, <c>group</c>).</param>
/// <param name="DeclaredPath">Declared <c>[DataSource]</c> path or pattern, if any.</param>
/// <param name="Files">Distinct project-relative input files read while loading this dataset.</param>
/// <param name="Single">Source span for single-object datasets.</param>
/// <param name="Items">Index-aligned source spans for list datasets (matches final hydrated order).</param>
/// <param name="References"><c>[Reference]</c> member links from this dataset to other datasets.</param>
/// <param name="SourceDirectory">Project-relative directory containing the source file declaring <c>[DataSource]</c>, when available (used by Development in-process reload).</param>
internal sealed record BevelDatasetProvenance(
    string Name,
    string Kind,
    string? DeclaredPath,
    IReadOnlyList<string> Files,
    BevelSourceSpan? Single = null,
    IReadOnlyList<BevelSourceSpan?>? Items = null,
    IReadOnlyList<BevelReferenceLink>? References = null,
    string? SourceDirectory = null);

/// <summary>A project-relative file path and optional 1-based inclusive line range.</summary>
internal sealed record BevelSourceSpan(
    string File,
    int? StartLine = null,
    int? EndLine = null);

/// <summary>Describes a <c>[Reference]</c> property linking items in one dataset to items in another.</summary>
internal sealed record BevelReferenceLink(
    string Member,
    string TargetDataset);

/// <summary>Tracks a generated site-data assembly and its DI service types so dev add-ons can inspect hydrated datasets.</summary>
internal sealed record BevelRegisteredDataSource(
    System.Reflection.Assembly Assembly,
    Type InterfaceType,
    Type ImplementationType);
