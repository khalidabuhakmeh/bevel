using Markdig.Extensions.CustomContainers;
using Markdig.Parsers;
using Markdig.Syntax;

namespace Bevel.Markdown.Internal;

/// <summary>
///     Recognizes <c>&lt;Name attr="v" /&gt;</c> alone on a line at the top level or directly inside a <c>:::</c> custom container (not in lists or quotes). Independent of <c>HtmlBlockParser</c>, so it
///     works with <c>DisableHtml()</c>. Never throws: problems go to <see cref="ComponentDocumentState.Problems"/>.
/// </summary>
/// <remarks>
///     The constructor's <c>isRegistered</c> is the handoff to the registry (Task 4 passes <c>registry.Contains</c>); null means
///     deferred mode (<c>ComponentTags.Always</c>, no registry): every self-closing PascalCase line is a component, nothing
///     is Malformed, and an open/close pair always stays HTML. With a registry, an unregistered self-closing tag is still a
///     component (the binder reports BEVELMD003); an unregistered open/close pair stays HTML.
/// </remarks>
internal sealed class ComponentBlockParser : BlockParser
{
    private readonly Func<string, bool>? _isRegistered;

    public ComponentBlockParser(Func<string, bool>? isRegistered)
    {
        _isRegistered = isRegistered;
        OpeningCharacters = ['<'];
    }

    public override bool CanInterrupt(BlockProcessor processor, Block blockToBreak) => blockToBreak is not ParagraphBlock; // never steal a paragraph's continuation

    public override BlockState TryOpen(BlockProcessor processor)
    {
        if (processor.IsCodeIndent || processor.CurrentContainer is not (MarkdownDocument or CustomContainer) || processor.Indent >= 4)
            return BlockState.None;

        var line = processor.Line;
        var text = line.Text.AsSpan(line.Start, line.Length);
        var shape = ComponentTagSyntax.Classify(text, out var name, out var attrs);
        if (shape == ComponentTagSyntax.Shape.None) return BlockState.None;

        var doc = processor.Document;
        var state = doc.GetData(ComponentExtension.DataKey) as ComponentDocumentState;
        if (state is null) doc.SetData(ComponentExtension.DataKey, state = new ComponentDocumentState());
        var lineNo = processor.LineIndex + 1;

        if (shape == ComponentTagSyntax.Shape.Unclosed)
        {
            if (_isRegistered is null || !_isRegistered(name)) return BlockState.None; // stays HTML
            state.Problems.Add(new ComponentProblem(Diagnostics.MalformedComponentTag, $"Malformed <{name}> tag at line {lineNo}. v1 supports only a self-closing tag alone on its own line: <{name} Param=\"value\" />.", lineNo));
            Push(processor, new MarkdownComponentBlock(this) { Nonce = state.Nonce, Malformed = true }, lineNo);
            return BlockState.BreakDiscard;
        }

        var parameters = ComponentTagSyntax.ParseAttributes(attrs, out var leftover);
        if (leftover.Length > 0)
            state.Problems.Add(new ComponentProblem(Diagnostics.BadComponentParameter, $"<{name}> at line {lineNo} has attributes it cannot read: '{leftover}'. Use Name=\"value\" with double quotes.", lineNo));

        state.Segments.Add(new MarkdownSegment(Component: name, Parameters: parameters, Line: lineNo));
        Push(processor, new MarkdownComponentBlock(this) { Nonce = state.Nonce, Index = state.Segments.Count - 1 }, lineNo);
        return BlockState.BreakDiscard;
    }

    private static void Push(BlockProcessor processor, MarkdownComponentBlock block, int lineNo)
    {
        block.Line = lineNo - 1;
        block.Column = processor.Column;
        block.Span = new Markdig.Syntax.SourceSpan(processor.Start, processor.Line.End);
        processor.NewBlocks.Push(block);
    }
}
