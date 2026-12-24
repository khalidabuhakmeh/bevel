using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Bevel;

/// <summary>
///     <c>.bevel-output.json</c>: the files Bevel wrote into an output directory (relative path → SHA-256). It makes
///     export safe to run into
///     a directory that also holds hand-written files (the web root): only listed files are ever replaced or deleted.
/// </summary>
internal static class BevelOutputManifest
{
    public const string FileName = ".bevel-output.json";

    /// <summary>Journal written before an export mutates the output; see <see cref="SavePending" />.</summary>
    public const string PendingFileName = ".bevel-output.pending.json";

    public const string LockFileName = ".bevel-output.lock";

    private static readonly JsonSerializerOptions Options = new()
        { WriteIndented = true, PropertyNameCaseInsensitive = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public static string Hash(byte[] bytes)
    {
        return Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    }

    public static string HashFile(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete,
            81920, FileOptions.SequentialScan);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }

    /// <summary>
    ///     Reads the previous manifest; entries that could escape the directory are dropped. A missing manifest means no
    ///     previous export.
    ///     An unreadable or corrupt manifest throws: guessing would either disown or wrongly own files.
    /// </summary>
    public static Dictionary<string, string> Load(string root)
    {
        return LoadAll(root).Files;
    }

    public static Loaded LoadAll(string root)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        var meta = new Dictionary<string, FileMeta>(StringComparer.Ordinal);
        var path = Path.Combine(root, FileName);
        if (!File.Exists(path)) return new Loaded(result, meta);

        return Parse(root, File.ReadAllText(path), path);
    }

    /// <summary>Parses manifest JSON that was already read (so a caller can hash and parse the very same bytes).</summary>
    public static Loaded Parse(string root, string json, string path)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        var meta = new Dictionary<string, FileMeta>(StringComparer.Ordinal);
        Model? model;
        try
        {
            model = JsonSerializer.Deserialize<Model>(json, Options);
        }
        catch (JsonException ex)
        {
            throw Corrupt(path, ex.Message);
        }

        if (model is null || model.Version != 1 || model.Files is null ||
            model.Files.Values.Any(static h => string.IsNullOrEmpty(h)))
            throw Corrupt(path, "unexpected structure or version");

        foreach (var (rel, hash) in model.Files)
            if (IsSafeRelative(root, rel))
            {
                result[rel] = hash;
                if (model.Meta is not null && model.Meta.TryGetValue(rel, out var m) && m is not null) meta[rel] = m;
            }

        Dictionary<string, string>? fingerprints = null;
        if (model.Fingerprints is { Count: > 0 })
        {
            fingerprints = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var (key, value) in model.Fingerprints)
            {
                if (string.IsNullOrEmpty(key) || string.IsNullOrEmpty(value) ||
                    key[0] != '/' || value[0] != '/') continue;
                if (IsSafeRelative(root, key[1..]) && IsSafeRelative(root, value[1..]))
                    fingerprints[key] = value;
            }

            if (fingerprints.Count == 0) fingerprints = null;
        }

        return new Loaded(result, meta, fingerprints);
    }

    private static InvalidOperationException Corrupt(string path, string why)
    {
        return new InvalidOperationException(
            $"Bevel cannot read the export manifest '{path}' ({why}). Bevel will not guess which files it owns. " +
            "Restore the file (for example from version control or a backup), or delete it to start over (then every existing file in the directory counts as hand-written and must be identical to the new export, or be removed).");
    }

    public static void Save(string root, Dictionary<string, string> files, Dictionary<string, FileMeta>? meta = null,
        IReadOnlyDictionary<string, string>? fingerprints = null)
    {
        var sorted = new SortedDictionary<string, string>(files, StringComparer.Ordinal);
        Dictionary<string, string>? sortedFingerprints = null;
        if (fingerprints is { Count: > 0 })
        {
            var sortedFp = new SortedDictionary<string, string>(StringComparer.Ordinal);
            foreach (var (key, value) in fingerprints) sortedFp[key] = value;
            sortedFingerprints = new Dictionary<string, string>(sortedFp, StringComparer.Ordinal);
        }
        var json = JsonSerializer.Serialize(
            new Model(1, new Dictionary<string, string>(sorted),
                meta is { Count: > 0 }
                    ? meta.Where(kv => files.ContainsKey(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value)
                    : null,
                sortedFingerprints), Options);
        WriteAtomic(Path.Combine(root, FileName), Encoding.UTF8.GetBytes(json + "\n"));
    }

    /// <summary>
    ///     Writes the pending journal (atomically): for every path the hashes Bevel may have written, i.e. the previous
    ///     manifest's, those of an earlier interrupted export, and the planned ones. A later export treats any listed hash as
    ///     Bevel's own, so a half-finished commit can be repaired.
    /// </summary>
    public static void SavePending(string root, Dictionary<string, SortedSet<string>> files)
    {
        var sorted = new SortedDictionary<string, string[]>(StringComparer.Ordinal);
        foreach (var (rel, hashes) in files) sorted[rel] = [.. hashes];
        var json = JsonSerializer.Serialize(new PendingModel(1, new Dictionary<string, string[]>(sorted)), Options);
        WriteAtomic(Path.Combine(root, PendingFileName), Encoding.UTF8.GetBytes(json + "\n"));
    }

    /// <summary>Reads the pending journal of an interrupted export (empty when there is none). Unsafe paths are dropped.</summary>
    public static Dictionary<string, HashSet<string>> LoadPending(string root)
    {
        var result = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        var path = Path.Combine(root, PendingFileName);
        if (!File.Exists(path)) return result;
        PendingModel? model;
        try
        {
            model = JsonSerializer.Deserialize<PendingModel>(File.ReadAllText(path), Options);
        }
        catch (JsonException ex)
        {
            throw CorruptPending(path, ex.Message);
        }

        if (model is null || model.Version != 1 || model.Files is null)
            throw CorruptPending(path, "unexpected structure or version");
        foreach (var (rel, hashes) in model.Files)
            if (IsSafeRelative(root, rel) && hashes is not null)
                result[rel] = new HashSet<string>(hashes.Where(static h => !string.IsNullOrEmpty(h)),
                    StringComparer.Ordinal);
        return result;
    }

    public static void DeletePending(string root)
    {
        var path = Path.Combine(root, PendingFileName);
        if (File.Exists(path)) File.Delete(path);
    }

    private static InvalidOperationException CorruptPending(string path, string why)
    {
        return new InvalidOperationException(
            $"Bevel cannot read the pending export journal '{path}' ({why}). It is left by an interrupted export. Delete it and, if files were modified by the interrupted export, delete the output files Bevel listed in '{FileName}' so they are regenerated.");
    }

    /// <summary>
    ///     Writes to a temporary file in the same directory, then renames over the target, so a crash never leaves a
    ///     half-written file.
    /// </summary>
    public static void WriteAtomic(string path, byte[] bytes)
    {
        ReplaceAtomic(path, tmp => File.WriteAllBytes(tmp, bytes));
    }

    public static void CopyAtomic(string source, string path)
    {
        ReplaceAtomic(path, tmp => File.Copy(source, tmp, true));
    }

    private static void ReplaceAtomic(string path, Action<string> writeTemp)
    {
        var tmp = Path.Combine(Path.GetDirectoryName(path)!, $".{Path.GetFileName(path)}.{Guid.NewGuid():N}.bevel-tmp");
        try
        {
            writeTemp(tmp);
            File.Move(tmp, path, true);
        }
        finally
        {
            if (File.Exists(tmp)) File.Delete(tmp);
        }
    }

    /// <summary>
    ///     Takes an exclusive OS-level lock on <c>.bevel-output.lock</c> so two exports cannot interleave in one directory.
    ///     A lock file left behind by a crashed export is not held by anyone, so it is simply taken over.
    /// </summary>
    public static FileStream AcquireLock(string root)
    {
        var path = Path.Combine(root, LockFileName);
        try
        {
            return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1,
                FileOptions.DeleteOnClose);
        }
        catch (IOException ex)
        {
            throw new InvalidOperationException(
                $"Another Bevel export into '{root}' is in progress (it holds '{LockFileName}'). Wait for it to finish and run the export again.",
                ex);
        }
    }

    /// <summary>Deletes one stale file (never following links) and then any directories that became empty.</summary>
    public static void DeleteStale(string root, string rel)
    {
        if (!IsSafeRelative(root, rel)) return;

        var full = Path.GetFullPath(Path.Combine(root, rel.Replace('/', Path.DirectorySeparatorChar)));
        try
        {
            BevelOutputSafety.EnsureNoLinks(root, full, rel);
        }
        catch (InvalidOperationException)
        {
            return;
        }

        if (File.Exists(full)) File.Delete(full);

        var dir = Path.GetDirectoryName(full);
        while (dir is not null && !BevelOutputSafety.SamePath(dir, root) && BevelOutputSafety.IsSameOrUnder(root, dir)
               && Directory.Exists(dir) && !BevelOutputSafety.IsLink(dir) &&
               !Directory.EnumerateFileSystemEntries(dir).Any())
        {
            Directory.Delete(dir);
            dir = Path.GetDirectoryName(dir);
        }
    }

    private static bool IsSafeRelative(string root, string rel)
    {
        if (string.IsNullOrWhiteSpace(rel) || Path.IsPathRooted(rel) || rel.Contains('\\') ||
            rel.Split('/').Any(static s => s is "" or "." or "..")) return false;
        var full = Path.GetFullPath(Path.Combine(root, rel.Replace('/', Path.DirectorySeparatorChar)));
        return !BevelOutputSafety.SamePath(full, root) && BevelOutputSafety.IsSameOrUnder(root, full);
    }

    private sealed record PendingModel(int Version, Dictionary<string, string[]> Files);

    private sealed record Model(
        int Version,
        Dictionary<string, string> Files,
        Dictionary<string, FileMeta>? Meta = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        Dictionary<string, string>? Fingerprints = null);

    /// <summary>Response details captured at export so a served file matches the rendered response.</summary>
    public sealed record FileMeta(int Status, string? ContentType);

    public sealed record Loaded(
        Dictionary<string, string> Files,
        Dictionary<string, FileMeta> Meta,
        Dictionary<string, string>? Fingerprints = null);
}
