using System.Text;

namespace Bevel.Images.Internal;

/// <summary>
///     Gives a served file one identity regardless of how the URL spelled it. On a case-insensitive (or
///     normalization-insensitive) file system the URL's letter case or Unicode form can differ from the name on disk and
///     still resolve to the same file, so the physical path built from the URL cannot be compared as a string. This maps
///     it to the file's real on-disk spelling by matching every segment against the actual entry names of its directory:
///     <list type="bullet">
///         <item>an exact (ordinal) match always wins and needs no revalidation (the name as written is the name on disk, whatever else was created since), so on a case-sensitive volume two files that differ only by case stay two identities;</item>
///         <item>otherwise a single case- and normalization-insensitive match is the real name (the file system itself resolved the URL, so one exists);</item>
///         <item>when the file system resolved the URL although no entry has that name (a Windows short 8.3 name, trailing dots or spaces that Windows ignores), the segment is folded (case, trailing dots/spaces, Unicode form);</item>
///         <item>several candidates without an exact match, or a listing that cannot be established as current, leave the segment as written: an unmerged key is always correct, it only costs a preparation.</item>
///     </list>
///     <para>
///         <b>When a listing may be used to merge.</b> Listings are cached per instance (one render scope; never process-wide).
///         A cached listing is used only for an exact match, or for a non-exact merge when it is known to be current at that
///         moment: it was read in this same decision, or the directory's last-write time (one stat, no enumeration) still equals the
///         value read <i>before</i> the listing was taken <i>and</i> that value was safely older than the moment of listing (by
///         <see cref="Margin" />, covering coarse timestamps; the "racy entry" rule git uses), so a change that left the
///         timestamp unchanged cannot hide inside the listing. Otherwise the directory is listed again for the decision. At most
///         <see cref="MaxRelistsPerDirectory" /> re-reads happen per directory per instance; afterwards non-exact spellings in that
///         directory are simply not merged. Any failure to establish freshness (the stat or the read throws) also leaves the
///         segment as written.
///     </para>
///     Nothing is written and no file system flag is guessed.
/// </summary>
internal sealed class SourceFileIdentity
{
    /// <summary>A listing is only trusted from its timestamp when the directory was last written this long before it was read.</summary>
    public static readonly TimeSpan Margin = TimeSpan.FromSeconds(2);

    /// <summary>Re-reads of one directory allowed per instance before non-exact spellings stop being merged.</summary>
    public const int MaxRelistsPerDirectory = 8;

    private sealed record Listing(IReadOnlyList<string> Names, DateTime? Stamp, DateTimeOffset TakenAt);

    private readonly Func<string, IReadOnlyList<string>> _list;
    private readonly Func<string, DateTime?> _lastWrite;
    private readonly Func<DateTimeOffset> _clock;
    private readonly object _lock = new();
    private readonly Dictionary<string, Listing?> _directories = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _relists = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _canonical = new(StringComparer.Ordinal);

    public SourceFileIdentity(Func<string, IReadOnlyList<string>>? listDirectory = null, Func<string, DateTime?>? lastWriteUtc = null,
        Func<DateTimeOffset>? clock = null)
    {
        _list = listDirectory ?? ListFromDisk;
        _lastWrite = lastWriteUtc ?? LastWriteFromDisk;
        _clock = clock ?? (static () => DateTimeOffset.UtcNow);
    }

    /// <summary>How many directory reads happened (tests: spellings must not multiply this).</summary>
    public int DirectoryListings { get; private set; }

    /// <summary>The identity string of <paramref name="physicalPath" />, a file under <paramref name="root" />.</summary>
    public string Canonical(string root, string physicalPath)
    {
        if (string.IsNullOrEmpty(root)) return physicalPath;
        lock (_lock)
        {
            if (_canonical.TryGetValue(physicalPath, out var known)) return known;
            var result = Compute(root, physicalPath);
            _canonical[physicalPath] = result;
            return result;
        }
    }

    private string Compute(string root, string physicalPath)
    {
        var relative = Path.GetRelativePath(root, physicalPath);
        if (relative.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(relative)) return physicalPath;

        var freshNow = new HashSet<string>(StringComparer.Ordinal); // directories read during this decision
        var current = root;
        foreach (var segment in relative.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            var real = segment;
            var names = Cached(current, freshNow);
            if (names is not null && !names.Contains(segment, StringComparer.Ordinal))
            {
                // Not exact: merging needs a listing known to be current right now.
                names = Current(current, freshNow);
                if (names is not null && !names.Contains(segment, StringComparer.Ordinal)) real = Match(names, segment);
            }

            current = Path.Combine(current, real);
        }

        return current;
    }

    private static string Match(IReadOnlyList<string> names, string segment)
    {
        var folded = Fold(segment);
        string? only = null;
        var count = 0;
        foreach (var name in names)
            if (string.Equals(Fold(name), folded, StringComparison.OrdinalIgnoreCase))
            {
                only = name;
                count++;
            }

        if (count == 1) return only!;
        if (count > 1) return segment;
        // The file system resolved this URL although no entry has that name: an alias (a Windows short 8.3 name, or trailing
        // dots and spaces that Windows ignores). Fold what we can so spellings that differ only by case, trailing dots/spaces
        // or Unicode form share one key. On a case-sensitive volume a resolving name always has an exact entry in a current
        // listing, so this cannot merge two real files there.
        return Fold(segment.TrimEnd('.', ' ')).ToUpperInvariant();
    }

    /// <summary>The cached (possibly stale) listing, reading it the first time. Only valid for an exact-match check.</summary>
    private IReadOnlyList<string>? Cached(string directory, HashSet<string> freshNow)
    {
        if (_directories.TryGetValue(directory, out var cached)) return cached?.Names;
        return Read(directory, freshNow)?.Names;
    }

    /// <summary>A listing that is current at this moment, or null when that cannot be established.</summary>
    private IReadOnlyList<string>? Current(string directory, HashSet<string> freshNow)
    {
        if (freshNow.Contains(directory)) return _directories[directory]?.Names;
        if (_directories.TryGetValue(directory, out var entry) && entry is not null && StillCurrent(directory, entry)) return entry.Names;

        // Stale or untrustworthy: read it again for this decision, within the per-directory bound.
        var relists = _relists.GetValueOrDefault(directory);
        if (relists >= MaxRelistsPerDirectory) return null;
        _relists[directory] = relists + 1;
        return Read(directory, freshNow)?.Names;
    }

    private bool StillCurrent(string directory, Listing entry)
    {
        if (entry.Stamp is not { } stamp) return false;
        if (entry.TakenAt - new DateTimeOffset(stamp, TimeSpan.Zero) <= Margin) return false; // racy: the stamp may not have moved for a later change
        try
        {
            return _lastWrite(directory) is { } now && now == stamp;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }

    private Listing? Read(string directory, HashSet<string> freshNow)
    {
        Listing? listing;
        try
        {
            DateTime? before;
            try
            {
                before = _lastWrite(directory); // read BEFORE listing: a change during the listing then shows as a difference later
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                before = null;
            }

            DirectoryListings++;
            var taken = _clock();
            listing = new Listing(_list(directory), before, taken);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            listing = null; // cannot read it: keep the spelling as written
        }

        _directories[directory] = listing;
        if (listing is not null) freshNow.Add(directory);
        return listing;
    }

    private static string Fold(string s)
    {
        try
        {
            return s.Normalize(NormalizationForm.FormC);
        }
        catch (ArgumentException)
        {
            return s; // not valid Unicode: compare as is
        }
    }

    private static IReadOnlyList<string> ListFromDisk(string directory) =>
        Directory.EnumerateFileSystemEntries(directory).Select(static p => Path.GetFileName(p)).ToArray();

    private static DateTime? LastWriteFromDisk(string directory)
    {
        var t = Directory.GetLastWriteTimeUtc(directory);
        return t.Year <= 1601 ? null : t; // a missing directory reports the file-time epoch
    }
}
