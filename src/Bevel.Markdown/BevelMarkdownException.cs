namespace Bevel.Markdown;

/// <summary>Thrown for Bevel.Markdown failures; carries a BEVELMD diagnostic id.</summary>
public sealed class BevelMarkdownException : Exception
{
    /// <summary>The diagnostic id, e.g. <c>BEVELMD001</c>.</summary>
    public string Id { get; }

    /// <summary>Creates the exception.</summary>
    public BevelMarkdownException(string id, string message, Exception? inner = null) : base(message, inner) => Id = id;
}
