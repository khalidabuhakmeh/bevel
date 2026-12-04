using System.Runtime.CompilerServices;

namespace Bevel.Images.Internal;

/// <summary>A kept variant the export must write: the cache file and the key it was encoded under.</summary>
internal sealed record CollectedVariant(string CachePath, string CacheKey, long SourceBytes = 0);

/// <summary>
///     Singleton that remembers which variant files each export needs, partitioned by export run: every operation takes
///     the run token core creates per export (<c>BevelExportState.Run</c>) and only ever sees or changes that run's own
///     entries, so concurrent exports in one host cannot mix or discard each other's variants. Pages render in parallel
///     scopes, so each run's set is thread-safe. The component records only while an export scope is active; in dev it
///     records nothing.
///     <para>
///         Lifecycle: records accumulate while pages render; the export contributor reads <see cref="Snapshot" /> and then
///         calls <see cref="Reset" /> for its run (also on failure). A run that fails before the contributor (a failed
///         render) is never reset explicitly: its set is held in a <see cref="ConditionalWeakTable{TKey,TValue}" /> keyed
///         by the run token, so it is collected once core drops the token, and no later export can see it because it has
///         a different token.
///     </para>
///     <para>
///         A null run means <see cref="DefaultRun" />, a single fixed run used by unit tests and tools that do not run
///         inside an export. A real export never uses it: the component and the contributor fail loudly when an export
///         scope has no run.
///     </para>
/// </summary>
internal sealed class ImageRequirementCollector
{
    /// <summary>The run used when none is given (tests and non-export callers); never produced by core.</summary>
    public static readonly object DefaultRun = new();

    private readonly ConditionalWeakTable<object, RunEntries> _runs = new();
    private readonly Func<bool> _isExporting;

    /// <summary>
    ///     DI constructor: always active. <c>&lt;BevelImage&gt;</c> decides per render (core's scoped
    ///     <c>BevelExportState.Active</c>, true for every export scope, also programmatic ones) whether to record.
    /// </summary>
    public ImageRequirementCollector() : this(static () => true)
    {
    }

    internal ImageRequirementCollector(Func<bool> isExporting) => _isExporting = isExporting;

    /// <summary>Number of entries recorded for <paramref name="run" />.</summary>
    public int Count(object? run = null) => _runs.TryGetValue(run ?? DefaultRun, out var set) ? set.Count : 0;

    /// <summary>Entries across all runs still held (diagnostics and tests).</summary>
    public int TotalCount => _runs.Sum(static kv => kv.Value.Count);

    /// <summary>
    ///     Records a kept variant for <paramref name="run" />. Returns false (nothing recorded) when not exporting.
    ///     Idempotent for the same path + key; a different key for the same path (or the same path in another casing)
    ///     within the run is BEVEL134. Other runs are never consulted.
    /// </summary>
    public bool Record(string variantRelPath, string cachePath, string cacheKey, long sourceBytes = 0, object? run = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(variantRelPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(cachePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(cacheKey);
        if (!_isExporting()) return false;
        if (variantRelPath.StartsWith('/') || variantRelPath.Contains('\\') ||
            variantRelPath.Split('/').Any(static s => s is "" or "." or ".."))
            throw new ArgumentException($"'{variantRelPath}' is not a safe relative output path.", nameof(variantRelPath));

        var set = _runs.GetValue(run ?? DefaultRun, static _ => new RunEntries());
        var existing = set.GetOrAdd(variantRelPath, new Entry(variantRelPath, new CollectedVariant(cachePath, cacheKey, sourceBytes)));
        if (!string.Equals(existing.Path, variantRelPath, StringComparison.Ordinal) ||
            !string.Equals(existing.Variant.CacheKey, cacheKey, StringComparison.Ordinal))
            throw new ImageDiagnosticException(Diagnostics.VariantConflict,
                $"Variant path '{variantRelPath}' was recorded with cache key '{cacheKey}' but '{existing.Path}' already has key '{existing.Variant.CacheKey}'. Two different images or settings produce the same output path; rename one of the sources.");
        return true;
    }

    /// <summary>Every variant recorded for <paramref name="run" />, sorted by path (ordinal), independent of recording order.</summary>
    public IReadOnlyList<KeyValuePair<string, CollectedVariant>> Snapshot(object? run = null) =>
        _runs.TryGetValue(run ?? DefaultRun, out var set) ? set.Snapshot() : [];

    /// <summary>Drops the entries of <paramref name="run" /> only.</summary>
    public void Reset(object? run = null) => _runs.Remove(run ?? DefaultRun);

    private sealed record Entry(string Path, CollectedVariant Variant);

    private sealed class RunEntries
    {
        private readonly object _lock = new();

        // Case-insensitive like core's case-collision check; the stored path keeps the first casing.
        private readonly Dictionary<string, Entry> _entries = new(StringComparer.OrdinalIgnoreCase);

        public int Count
        {
            get
            {
                lock (_lock) return _entries.Count;
            }
        }

        public Entry GetOrAdd(string path, Entry entry)
        {
            lock (_lock)
            {
                if (_entries.TryGetValue(path, out var existing)) return existing;
                _entries[path] = entry;
                return entry;
            }
        }

        public IReadOnlyList<KeyValuePair<string, CollectedVariant>> Snapshot()
        {
            lock (_lock)
                return _entries.Values.OrderBy(static e => e.Path, StringComparer.Ordinal)
                    .Select(static e => KeyValuePair.Create(e.Path, e.Variant)).ToArray();
        }
    }
}
