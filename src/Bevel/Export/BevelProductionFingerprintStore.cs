using System.Text;
using Microsoft.Extensions.Options;

namespace Bevel;

/// <summary>
///     Manifest-backed cache of fingerprinted asset mappings for non-Development live serving and
///     <see cref="BevelAssetCachingExtensions.UseBevelAssetCaching" />. Always returns <c>null</c> / <c>false</c> in
///     Development, during an export, or when <see cref="BevelAssetFingerprintingOptions.Enabled" /> is <c>false</c>.
/// </summary>
internal sealed class BevelProductionFingerprintStore(
    IOptions<BevelOptions> options,
    BevelExportRequestProvider export,
    BevelExportedFileServer fileServer)
{
    private readonly object _gate = new();
    private IReadOnlyDictionary<string, string>? _fingerprints;
    private HashSet<string>? _fingerprintedPaths;
    private string? _manifestHash;
    private (long Length, DateTime WriteTimeUtc)? _manifestStamp;

    private bool Active =>
        options.Value.Fingerprinting.Enabled &&
        !fileServer.EffectiveIsDevelopment &&
        !export.Request.Enabled &&
        fileServer.OutputIsWebRoot();

    public IReadOnlyDictionary<string, string>? GetFingerprints()
    {
        if (!Active) return null;
        return Refresh().Fingerprints;
    }

    public bool IsFingerprintedAsset(string? sitePath)
    {
        if (!Active || string.IsNullOrEmpty(sitePath)) return false;
        return Refresh().Paths?.Contains(sitePath) == true;
    }

    public void Invalidate()
    {
        lock (_gate)
        {
            _manifestStamp = null;
            _manifestHash = null;
            _fingerprints = null;
            _fingerprintedPaths = null;
        }
    }

    private (IReadOnlyDictionary<string, string>? Fingerprints, HashSet<string>? Paths) Refresh()
    {
        var webRoot = fileServer.WebRoot;
        if (File.Exists(Path.Combine(webRoot, BevelOutputManifest.PendingFileName)))
            return (null, null);

        var path = Path.Combine(webRoot, BevelOutputManifest.FileName);
        var info = new FileInfo(path);
        (long, DateTime)? stamp = info.Exists ? (info.Length, info.LastWriteTimeUtc) : null;
        lock (_gate)
        {
            if (Equals(stamp, _manifestStamp)) return (_fingerprints, _fingerprintedPaths);
        }

        string? json = null;
        string? hash = null;
        if (stamp is not null)
            try
            {
                var bytes = File.ReadAllBytes(path);
                json = Encoding.UTF8.GetString(bytes);
                hash = BevelOutputManifest.Hash(bytes);
            }
            catch (IOException)
            {
                stamp = null;
            }

        lock (_gate)
        {
            if (Equals(stamp, _manifestStamp)) return (_fingerprints, _fingerprintedPaths);

            _manifestStamp = stamp;
            if (hash is not null && hash == _manifestHash)
                return (_fingerprints, _fingerprintedPaths);

            Dictionary<string, string>? fingerprints = null;
            HashSet<string>? paths = null;
            if (json is not null)
                try
                {
                    var loaded = BevelOutputManifest.Parse(webRoot, json, path);
                    if (loaded.Fingerprints is { Count: > 0 } map)
                    {
                        fingerprints = map;
                        paths = new HashSet<string>(map.Values, StringComparer.OrdinalIgnoreCase);
                    }
                }
                catch (InvalidOperationException)
                {
                    // Corrupt manifest: fail safe by leaving fingerprints unset.
                }

            _manifestHash = hash;
            _fingerprints = fingerprints;
            _fingerprintedPaths = paths;
            return (_fingerprints, _fingerprintedPaths);
        }
    }
}
