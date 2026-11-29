namespace Bevel.Docs.Data.Markdown;

/// <summary>
///     The Material Symbols names that exist in the vendored subset font. The manifest
///     (<c>wwwroot/fonts/material-symbols.icons.txt</c>) is the single source: edit it, then run <c>eng/fetch-icons.sh</c>.
/// </summary>
public static class IconNames
{
    public const string ManifestRepoPath = "@/docs/Bevel.Docs/wwwroot/fonts/material-symbols.icons.txt";

    public static HashSet<string> Parse(string manifest)
        => manifest.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(static l => !l.StartsWith('#')).ToHashSet(StringComparer.Ordinal);

    /// <summary>Loads the manifest through the repo-file reader (a tracked build input). Null when no reader is available.</summary>
    public static HashSet<string>? Load(DocsRenderContext context)
    {
        try
        {
            return Parse(context.ReadFile(ManifestRepoPath));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>Up to <paramref name="count" /> manifest names closest to <paramref name="name" />.</summary>
    public static IEnumerable<string> Nearest(HashSet<string> known, string name, int count = 3)
        => known.OrderBy(k => (k.Contains(name, StringComparison.Ordinal) || name.Contains(k, StringComparison.Ordinal) ? 0 : 1000)
                              + Distance(k, name)).ThenBy(k => k, StringComparer.Ordinal).Take(count);

    private static int Distance(string a, string b)
    {
        var d = new int[a.Length + 1, b.Length + 1];
        for (var i = 0; i <= a.Length; i++) d[i, 0] = i;
        for (var j = 0; j <= b.Length; j++) d[0, j] = j;
        for (var i = 1; i <= a.Length; i++)
        for (var j = 1; j <= b.Length; j++)
            d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
        return d[a.Length, b.Length];
    }
}
