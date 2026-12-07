using Markdig.Parsers;
using Markdig.Syntax;

namespace Bevel.Markdown.Internal;

/// <summary>A problem found while parsing a component tag. Recorded in document data; never thrown by the parser.</summary>
internal sealed record ComponentProblem(string Id, string Message, int Line);

/// <summary>Per-document parse state, stored with <c>document.SetData</c>.</summary>
internal sealed class ComponentDocumentState
{
    public string Nonce { get; } = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(12));
    public List<MarkdownSegment> Segments { get; } = [];
    public List<ComponentProblem> Problems { get; } = [];
}

/// <summary>One component tag on its own line. <see cref="Index"/> is the position in the document's segment list (-1 when malformed).</summary>
internal sealed class MarkdownComponentBlock(BlockParser parser) : LeafBlock(parser)
{
    public required string Nonce { get; init; }
    public int Index { get; init; } = -1;
    public bool Malformed { get; init; }
}
