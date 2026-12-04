namespace Bevel.StructuredData.Internal;

/// <summary>Severity of a <see cref="StructuredDataIssue"/>.</summary>
internal enum IssueSeverity { Warning, Error }

/// <summary>
///     One validation finding. <see cref="Message"/> must be a fixed phrase (never content values). <see cref="File"/> and
///     <see cref="Block"/> are filled in by the export step; rule implementations leave them default.
/// </summary>
internal sealed record StructuredDataIssue(string Code, IssueSeverity Severity, string Message)
{
    /// <summary><c>true</c> when <see cref="Severity"/> is <see cref="IssueSeverity.Error"/>.</summary>
    public bool IsError => Severity == IssueSeverity.Error;

    /// <summary>Path relative to the output directory (raw; sanitize before logging).</summary>
    public string File { get; init; } = "";

    /// <summary>Sanitized node <c>@id</c> the finding is about, when known.</summary>
    public string? NodeId { get; init; }

    /// <summary>Schema.org type the finding is about (for example <c>Article</c>).</summary>
    public string? NodeType { get; init; }

    /// <summary>Property involved (for example <c>image</c>), when known.</summary>
    public string? Property { get; init; }

    /// <summary>Documentation link for the guidance, when known.</summary>
    public string? DocUrl { get; init; }

    /// <summary>Zero-based ld+json block index in the file, or -1 when not block-specific.</summary>
    public int Block { get; init; } = -1;
}

/// <summary>
///     Per-document rules (BEVEL120/121/122/124) run on each parsed JSON-LD root. Task 7 supplies the real implementation;
///     the default registered by <c>AddBevelStructuredData</c> is a no-op.
/// </summary>
internal interface IJsonLdDocumentRules
{
    IEnumerable<StructuredDataIssue> Check(System.Text.Json.JsonElement root);
}

internal sealed class NoOpJsonLdDocumentRules : IJsonLdDocumentRules
{
    public IEnumerable<StructuredDataIssue> Check(System.Text.Json.JsonElement root) => [];
}
