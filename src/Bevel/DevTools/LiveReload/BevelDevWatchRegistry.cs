using System.Collections.Concurrent;

namespace Bevel;

/// <summary>A folder-to-URL mapping watched in Development for instant CSS/asset hot-swap.</summary>
internal sealed record BevelWatchedAssetMapping(
    string Directory,
    string RequestPathPrefix,
    IReadOnlyList<string> Patterns);

/// <summary>
///     Tracks extra source folders mapped at startup by extensions (such as <c>Bevel.Minify</c>'s
///     <c>MapMinifiedAssets("Styles", "/css", "**/*.css")</c>) so the Development file watcher knows which URLs to
///     hot-swap when a file changes on disk.
/// </summary>
internal sealed class BevelDevWatchRegistry
{
    private readonly ConcurrentBag<BevelWatchedAssetMapping> _mappings = [];

    /// <summary>Registers a source directory and its URL prefix for Development live reload.</summary>
    public void Register(string directory, string requestPathPrefix, IReadOnlyList<string> patterns)
    {
        if (string.IsNullOrWhiteSpace(directory)) return;
        var full = Path.GetFullPath(directory);
        var prefix = string.IsNullOrWhiteSpace(requestPathPrefix) ? "" : requestPathPrefix.TrimEnd('/');
        _mappings.Add(new BevelWatchedAssetMapping(full, prefix, patterns.ToArray()));
    }

    /// <summary>Snapshot of all registered folder mappings.</summary>
    public IReadOnlyList<BevelWatchedAssetMapping> GetMappings() => _mappings.ToArray();
}
