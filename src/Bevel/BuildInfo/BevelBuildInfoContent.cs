using System.Collections;
using System.ComponentModel;

namespace Bevel;

/// <summary>
///     Implemented by the generated site data class so <see cref="BevelBuildInfo" /> can be resolved from dependency
///     injection without reflection. Public (and hidden from IntelliSense) only because the implementation is generated
///     into the user's assembly, which cannot see internal types of Bevel.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public interface IBevelBuildInfoSource
{
    /// <summary>The build information compiled into this assembly.</summary>
    BevelBuildInfo BuildInfo { get; }
}

/// <summary>Support for generated code. Not intended to be called from user code.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class BevelBuildInfoContent
{
    /// <summary>
    ///     A read-only dictionary that calls <paramref name="counts" /> once, on first access (thread-safe), so reading
    ///     <c>Data.Build</c> does not load datasets that are never used.
    /// </summary>
    /// <param name="counts">Supplies one entry per dataset: its name and item count.</param>
    public static IReadOnlyDictionary<string, int> Lazy(Func<IEnumerable<KeyValuePair<string, int>>> counts)
    {
        ArgumentNullException.ThrowIfNull(counts);
        return new LazyCounts(counts);
    }

    private sealed class LazyCounts(Func<IEnumerable<KeyValuePair<string, int>>> factory)
        : IReadOnlyDictionary<string, int>
    {
        private readonly Lazy<Dictionary<string, int>> _inner = new(() =>
        {
            var d = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var kv in factory()) d[kv.Key] = kv.Value;
            return d;
        }, LazyThreadSafetyMode.ExecutionAndPublication);

        public int this[string key] => _inner.Value[key];
        public IEnumerable<string> Keys => _inner.Value.Keys;
        public IEnumerable<int> Values => _inner.Value.Values;
        public int Count => _inner.Value.Count;
        public bool ContainsKey(string key) => _inner.Value.ContainsKey(key);
        public bool TryGetValue(string key, out int value) => _inner.Value.TryGetValue(key, out value);
        public IEnumerator<KeyValuePair<string, int>> GetEnumerator() => _inner.Value.GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
