namespace Bevel.Markdown;

/// <summary>Thrown for Bevel.Markdown failures; carries a BEVELMD diagnostic id.</summary>
public sealed class BevelMarkdownException : Exception
{
    /// <summary>The diagnostic id, e.g. <c>BEVELMD001</c>.</summary>
    public string Id { get; }

    /// <summary>Preview: shape may change before 1.0. Source name (e.g. file path) the error came from, if known.</summary>
    public string? SourceName { get; init; }

    /// <summary>Preview: shape may change before 1.0. 1-based line the error came from, if known.</summary>
    public int? Line { get; init; }

    /// <summary>Creates the exception.</summary>
    public BevelMarkdownException(string id, string message, Exception? inner = null) : base(message, inner) => Id = id;
}
