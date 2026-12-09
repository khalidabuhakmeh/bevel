// Classes: badge badge--since|experimental|new|deprecated; icon inside (.icon). Icons: history, science, new_releases, block.
// Syntax: :since[0.5]  :badge[experimental|new|deprecated]. DOCS016: unknown badge kind or bad version.

using System.Text.RegularExpressions;
using Markdig;
using Markdig.Helpers;
using Markdig.Parsers;
using Markdig.Renderers;
using Markdig.Renderers.Html;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using Bevel.Docs.Data;

namespace Bevel.Docs.Data.Markdown;

/// <summary>Inline badges: <c>:since[0.5]</c> and <c>:badge[experimental]</c>.</summary>
public sealed class BadgeExtension : IDocsMarkdownExtension
{
    private static readonly Dictionary<string, (string Label, string Icon)> Kinds =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["experimental"] = ("Experimental", "science"),
            ["new"] = ("New", "new_releases"),
            ["deprecated"] = ("Deprecated", "block")
        };

    public int Order => 30;

    public void Setup(MarkdownPipelineBuilder pipeline)
    {
        if (!pipeline.InlineParsers.Contains<BadgeParser>())
            pipeline.InlineParsers.Insert(0, new BadgeParser());
    }

    public void Setup(MarkdownPipeline pipeline, IMarkdownRenderer renderer)
    {
        if (renderer is HtmlRenderer html && !html.ObjectRenderers.Contains<BadgeRenderer>())
            html.ObjectRenderers.Add(new BadgeRenderer());
    }

    public void Process(MarkdownDocument document, DocsRenderContext context)
    {
        foreach (var badge in document.Descendants<BadgeInline>().ToList())
        {
            if (badge.Kind == "since")
            {
                if (!VersionPattern.IsMatch(badge.Value))
                    context.Error("DOCS016",
                        $"Invalid version ':since[{badge.Value}]'. Use a version such as 0.5 or 1.2.0.", badge.Line);
                if (!DocsFeatures.ShowSinceBadges) Consume(badge);
            }
            else if (!Kinds.ContainsKey(badge.Value))
                context.Error("DOCS016",
                    $":badge[{badge.Value}] is not a known badge. Use one of: {string.Join(", ", Kinds.Keys)}.",
                    badge.Line);
        }
    }

    /// <summary>Removes a hidden marker and the space that would be left doubled or dangling around it.</summary>
    private static void Consume(BadgeInline badge)
    {
        var next = badge.NextSibling as LiteralInline;
        var atEdge = badge.NextSibling is null ||
                     next is { Content.Length: > 0 } && !char.IsLetterOrDigit(next.Content.Text[next.Content.Start]);
        if (atEdge && badge.PreviousSibling is LiteralInline { Content.Length: > 0 } prev)
        {
            var slice = prev.Content;
            while (slice.Length > 0 && slice.Text[slice.End] == ' ') slice.End--;
            prev.Content = slice;
        }

        badge.Remove();
    }

    private static readonly Regex VersionPattern = new(@"^\d+(\.\d+){0,2}$", RegexOptions.Compiled);

    internal static (string Label, string Icon, string Modifier)? Describe(BadgeInline badge)
    {
        if (badge.Kind == "since") return ($"Since {badge.Value}", "history", "since");
        return Kinds.TryGetValue(badge.Value, out var k) ? (k.Label, k.Icon, badge.Value.ToLowerInvariant()) : null;
    }

    public sealed class BadgeInline : LeafInline
    {
        public string Kind { get; init; } = "";
        public string Value { get; init; } = "";
    }

    private sealed class BadgeParser : InlineParser
    {
        public BadgeParser() => OpeningCharacters = [':'];

        public override bool Match(InlineProcessor processor, ref StringSlice slice)
        {
            var text = slice.Text;
            var start = slice.Start;
            var kind = Starts(text, start, ":since[") ? "since" : Starts(text, start, ":badge[") ? "badge" : null;
            if (kind is null) return false;
            var open = start + kind.Length + 2;
            var close = text.IndexOf(']', open, slice.End - open + 1);
            if (close < 0) return false;
            var value = text.Substring(open, close - open).Trim();
            processor.Inline = new BadgeInline
            {
                Kind = kind,
                Value = value,
                Line = processor.LineIndex,
                Span = new SourceSpan(processor.GetSourcePosition(start, out _, out _),
                    processor.GetSourcePosition(close, out _, out _))
            };
            slice.Start = close + 1;
            return true;
        }

        private static bool Starts(string text, int at, string prefix) =>
            string.CompareOrdinal(text, at, prefix, 0, prefix.Length) == 0;
    }

    private sealed class BadgeRenderer : HtmlObjectRenderer<BadgeInline>
    {
        protected override void Write(HtmlRenderer renderer, BadgeInline obj)
        {
            if (obj.Kind == "since" && !DocsFeatures.ShowSinceBadges) return;
            if (Describe(obj) is not var (label, icon, modifier)) return;
            renderer.Write(
                $"<span class=\"badge badge--{modifier}\">{ComponentBlocks.Icon(icon)}{ComponentBlocks.Esc(label)}</span>");
        }
    }
}
