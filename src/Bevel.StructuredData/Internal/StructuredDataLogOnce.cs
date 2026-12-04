using System.Collections.Concurrent;

namespace Bevel.StructuredData.Internal;

/// <summary>Process-wide "log once" registry. Capped so unbounded distinct keys cannot grow memory (past the cap it logs every time).</summary>
internal sealed class StructuredDataLogOnce
{
    private const int Cap = 4096;
    private readonly ConcurrentDictionary<string, byte> _seen = new(StringComparer.Ordinal);

    public bool FirstTime(string key)
    {
        if (_seen.Count >= Cap) return !_seen.ContainsKey(key);
        return _seen.TryAdd(key, 0);
    }
}
