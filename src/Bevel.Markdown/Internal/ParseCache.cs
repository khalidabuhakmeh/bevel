using Markdig;
using Markdig.Syntax;

namespace Bevel.Markdown.Internal;

/// <summary>
///     Tiny LRU of parsed documents keyed by string instance. Several processors run on the same body in a row,
///     so this gives about one parse per body. Holds ASTs only (never HTML) and must be treated as read-only.
/// </summary>
internal sealed class ParseCache(MarkdownPipeline pipeline, int capacity = 8)
{
    private readonly object _gate = new();
    private readonly List<(string Source, MarkdownDocument Document)> _entries = [];

    public int Hits { get; private set; }
    public int Misses { get; private set; }
    public int Count { get { lock (_gate) { return _entries.Count; } } }

    public MarkdownDocument Get(string markdown)
    {
        lock (_gate)
        {
            for (var i = 0; i < _entries.Count; i++)
            {
                if (ReferenceEquals(_entries[i].Source, markdown))
                {
                    var hit = _entries[i];
                    _entries.RemoveAt(i);
                    _entries.Insert(0, hit);
                    Hits++;
                    return hit.Document;
                }
            }

            Misses++;
            var document = Markdig.Markdown.Parse(markdown, pipeline);
            _entries.Insert(0, (markdown, document));
            if (_entries.Count > capacity)
            {
                _entries.RemoveAt(_entries.Count - 1);
            }

            return document;
        }
    }
}
